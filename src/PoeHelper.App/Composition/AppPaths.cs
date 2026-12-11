using System.IO;

namespace PoeHelper.App.Composition;

public static class AppPaths
{
    private static readonly string LocalAppData = Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);
    private static readonly string[] UserFiles = ["settings.json", "farm-presets.json"];

    public static string DataDir { get; } = Path.Combine(LocalAppData, "PoeHelper");

    public static string LogDir => Path.Combine(DataDir, "logs");
    public static string SettingsFile => Path.Combine(DataDir, "settings.json");
    public static string NinjaCache => Path.Combine(DataDir, "ninja-cache");
    public static string Poe2DbCache => Path.Combine(DataDir, "poe2db");
    public static readonly TimeSpan Poe2DbMaxAge = TimeSpan.FromDays(7);
    public static string TradeCache => Path.Combine(DataDir, "trade-cache");
    public static string NamesCache => Path.Combine(DataDir, "item-names");
    public static readonly TimeSpan NamesMaxAge = TimeSpan.FromDays(3);
    public static string ZoneLayouts => Path.Combine(DataDir, "zone-layouts");
    public static string Icons => Path.Combine(DataDir, "icons");
    public static string FarmPresets => Path.Combine(DataDir, "farm-presets.json");

    // The program used to be called PoE Price: carry the user's settings over once, caches are downloaded again.
    public static void ImportLegacyData()
    {
        var legacy = Path.Combine(LocalAppData, "PoePrice");
        if (Directory.Exists(DataDir) || !Directory.Exists(legacy))
            return;
        Directory.CreateDirectory(DataDir);
        foreach (var name in UserFiles.Where(f => File.Exists(Path.Combine(legacy, f))))
            File.Copy(Path.Combine(legacy, name), Path.Combine(DataDir, name));
    }
}
