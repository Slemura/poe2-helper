using System.IO;
using System.Text.Json;
using System.Text.Json.Nodes;

namespace PoeHelper.App.Services;

// %LOCALAPPDATA%\PoeHelper\settings.json. The same file holds the leagues (read by LeagueSettings):
// saving merges and keeps unknown keys.
public sealed class AppSettings
{
    public const double MinScale = 0.5, MaxScale = 3;
    public const double MinOpacity = 0.3;

    private static string FilePath => AppPaths.SettingsFile;

    public double PlateScale { get; set; } = 1;

    public double NameScale { get; set; } = 1;

    public double Opacity { get; set; } = 1;

    public PlatePosition Position { get; set; } = PlatePosition.SideLeft;

    public const double MinUiScale = 0.8, MaxUiScale = 2;

    public double UiScale { get; set; } = 1.2;

    public bool FadeIn { get; set; } = true;

    public bool ZoneHints { get; set; } = true;

    // The game client's language: "en" or "ru" (hover OCR and item names).
    public string GameLanguage { get; set; } = "en";

    public static readonly string[] GameLanguages = ["en", "ru"];

    // The overlays are listed in OBS's "Window Capture" (no tool window style).
    public bool CaptureOverlays { get; set; }

    // DIP, not maximized; null until saved.
    public System.Windows.Rect? Window { get; private set; }

    public bool WindowMaximized { get; private set; }

    // DIP; null means the default share of the window.
    public double? CraftItemWidth { get; private set; }

    public string? FarmPreset { get; private set; }

    // Item class pages (ModPage ids) chosen on the levelling tab.
    public IReadOnlyList<string> LevellingPages { get; private set; } = [];

    // A notice over the game when a zone starts new bases of those classes.
    public bool LevellingNotices { get; private set; } = true;

    // Ctrl+Alt+C over a levelling item adds the better bases and mod tiers.
    public bool LevellingCopyHints { get; private set; } = true;

    // The crafting plan (stages to all targets) is computed; off leaves only the step hints.
    public bool CraftPlan { get; private set; } = true;

    public static AppSettings Load()
    {
        var settings = new AppSettings();
        try
        {
            if (File.Exists(FilePath) && JsonNode.Parse(File.ReadAllText(FilePath)) is JsonObject json)
            {
                settings.PlateScale = Read(json, "plateScale");
                settings.NameScale = Read(json, "nameScale");
                if (json.ContainsKey("uiScale"))
                    settings.UiScale = Read(json, "uiScale", MinUiScale, MaxUiScale);
                settings.Opacity = Read(json, "opacity", MinOpacity, 1);
                if (json["position"] is JsonValue p && p.TryGetValue<string>(out var position) &&
                    Enum.TryParse<PlatePosition>(position, ignoreCase: true, out var parsed))
                    settings.Position = parsed;
                if (json["fadeIn"] is JsonValue f && f.TryGetValue<bool>(out var fade))
                    settings.FadeIn = fade;
                if (json["zoneHints"] is JsonValue z && z.TryGetValue<bool>(out var zoneHints))
                    settings.ZoneHints = zoneHints;
                if (json["gameLanguage"] is JsonValue gl && gl.TryGetValue<string>(out var language) && GameLanguages.Contains(language))
                    settings.GameLanguage = language;
                if (json["captureOverlays"] is JsonValue co && co.TryGetValue<bool>(out var captureOverlays))
                    settings.CaptureOverlays = captureOverlays;
                if (Num(json, "craftItemWidth") is { } itemWidth and > 0)
                    settings.CraftItemWidth = itemWidth;
                if (json["craftPlan"] is JsonValue cp && cp.TryGetValue<bool>(out var craftPlan))
                    settings.CraftPlan = craftPlan;
                if (json["farmPreset"] is JsonValue fp && fp.TryGetValue<string>(out var farmPreset))
                    settings.FarmPreset = farmPreset;
                if (json["levellingPages"] is JsonArray lp)
                    settings.LevellingPages = lp.OfType<JsonValue>().Select(v => v.TryGetValue<string>(out var id) ? id : null)
                        .OfType<string>().ToList();
                if (json["levellingNotices"] is JsonValue ln && ln.TryGetValue<bool>(out var levellingNotices))
                    settings.LevellingNotices = levellingNotices;
                if (json["levellingCopyHints"] is JsonValue lh && lh.TryGetValue<bool>(out var levellingCopyHints))
                    settings.LevellingCopyHints = levellingCopyHints;
                if (json["window"] is JsonObject w && Num(w, "left") is { } left && Num(w, "top") is { } top &&
                    Num(w, "width") is { } width && Num(w, "height") is { } height && width > 0 && height > 0)
                {
                    settings.Window = new System.Windows.Rect(left, top, width, height);
                    settings.WindowMaximized = w["maximized"] is JsonValue m && m.TryGetValue<bool>(out var max) && max;
                }
            }
        }
        catch (Exception e)
        {
            AppLog.Error("settings.json could not be read", e);
        }
        return settings;
    }

    public void Save()
    {
        try
        {
            var json = File.Exists(FilePath) && JsonNode.Parse(File.ReadAllText(FilePath)) is JsonObject existing ? existing : new JsonObject();
            json["plateScale"] = Math.Round(PlateScale, 2);
            json["nameScale"] = Math.Round(NameScale, 2);
            json["uiScale"] = Math.Round(UiScale, 2);
            json["opacity"] = Math.Round(Opacity, 2);
            json["position"] = Position.ToString();
            json["fadeIn"] = FadeIn;
            json["zoneHints"] = ZoneHints;
            json["gameLanguage"] = GameLanguage;
            json["captureOverlays"] = CaptureOverlays;
            json.Remove("zoneRecord"); // minimap recording, removed in 0.5.1
            Directory.CreateDirectory(AppPaths.DataDir);
            File.WriteAllText(FilePath, json.ToJsonString(new JsonSerializerOptions { WriteIndented = true }));
        }
        catch (Exception e)
        {
            AppLog.Error("settings.json could not be saved", e);
        }
    }

    public static void SaveWindow(System.Windows.Rect bounds, bool maximized) => Merge(json => json["window"] = new JsonObject
    {
        ["left"] = Math.Round(bounds.Left),
        ["top"] = Math.Round(bounds.Top),
        ["width"] = Math.Round(bounds.Width),
        ["height"] = Math.Round(bounds.Height),
        ["maximized"] = maximized,
    });

    public static void SaveCraftItemWidth(double? width) => Merge(json =>
    {
        if (width == null)
            json.Remove("craftItemWidth");
        else
            json["craftItemWidth"] = Math.Round(width.Value);
    });

    public void SaveCraftPlan(bool on)
    {
        CraftPlan = on;
        Merge(json => json["craftPlan"] = on);
    }

    public void SaveLevellingPages(IEnumerable<string> ids)
    {
        LevellingPages = ids.ToList();
        Merge(json => json["levellingPages"] = new JsonArray(LevellingPages.Select(id => (JsonNode)JsonValue.Create(id)).ToArray()));
    }

    public void SaveLevellingNotices(bool on)
    {
        LevellingNotices = on;
        Merge(json => json["levellingNotices"] = on);
    }

    public void SaveLevellingCopyHints(bool on)
    {
        LevellingCopyHints = on;
        Merge(json => json["levellingCopyHints"] = on);
    }

    public void SaveFarmPreset(string? name)
    {
        if (name == FarmPreset)
            return;
        FarmPreset = name;
        Merge(json =>
        {
            if (name == null)
                json.Remove("farmPreset");
            else
                json["farmPreset"] = name;
        });
    }

    private static double? Num(JsonObject json, string key) =>
        json[key] is JsonValue v && v.TryGetValue<double>(out var d) && double.IsFinite(d) ? d : null;

    private static void Merge(Action<JsonObject> change)
    {
        try
        {
            var json = File.Exists(FilePath) && JsonNode.Parse(File.ReadAllText(FilePath)) is JsonObject existing ? existing : new JsonObject();
            change(json);
            Directory.CreateDirectory(AppPaths.DataDir);
            File.WriteAllText(FilePath, json.ToJsonString(new JsonSerializerOptions { WriteIndented = true }));
        }
        catch (Exception e)
        {
            AppLog.Error("settings.json could not be saved", e);
        }
    }

    private static double Read(JsonObject json, string key, double min = MinScale, double max = MaxScale) =>
        json[key] is JsonValue v && v.TryGetValue<double>(out var d) ? Math.Clamp(d, min, max) : 1;
}
