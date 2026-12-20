using System.Net;
using System.Text.Json;
using System.Text.RegularExpressions;

namespace PoeHelper.Infrastructure.Poe2Db;

public static partial class Poe2DbModParser
{
    private static readonly string[] TableSections = ["normal", "desecrated", "essence", "perfect_essence"];
    private const int GuessedWeight = 1000;

    public static ModPool Parse(string page, string json, DateTime fetchedAt)
    {
        using var doc = JsonDocument.Parse(json);
        var root = doc.RootElement;

        var normal = ReadSection(root, "normal", AffixSource.Normal);
        // A new item class (Flails) has no community weights yet: every mod shows 1 (unknown), and nothing could roll.
        // Then every mod rolls equally often; the catalog says the chances are rough.
        var guessed = normal.Count > 0 && normal.All(m => m.Weight == null);
        if (guessed)
            normal = normal.Select(m => m with { Weight = GuessedWeight }).ToList();
        var normalTemplates = normal.Select(m => (m.Kind, m.Template)).ToHashSet();
        string? CraftedLadder(AffixKind kind, string template) => normalTemplates.Contains((kind, template)) ? null : "crafted";
        var essences = ReadSection(root, "essence", AffixSource.Essence, CraftedLadder)
            .Concat(ReadSection(root, "perfect_essence", AffixSource.Essence, CraftedLadder))
            .DistinctBy(m => (m.Name, m.Kind, m.Text)).ToList();
        var sections = SectionsOf(root);
        var others = sections.Where(s => !TableSections.Contains(s.Key))
            .SelectMany(s => ReadSection(root, s.Key, AffixSource.Other))
            .DistinctBy(m => (m.Category, m.Name, m.Kind, m.Text)).ToList();

        var pool = new ModPool
        {
            Page = page,
            Normal = normal,
            Desecrated = ReadSection(root, "desecrated", AffixSource.Desecrated),
            Essence = essences,
            Others = others,
            Socketables = ReadSocketables(root),
            Sections = sections,
            FetchedAt = fetchedAt,
            WeightsGuessed = guessed,
        };
        ModPages.AssignTiers(pool.Normal);
        ModPages.AssignTiers(pool.Desecrated);
        foreach (var section in others.GroupBy(m => m.Category))
            ModPages.AssignTiers(section.ToList());
        return pool;
    }

    public static string CleanText(string html)
    {
        var text = LineBreak().Replace(html, " / ");
        text = Tag().Replace(text, "");
        text = WebUtility.HtmlDecode(text).Replace('—', '–');
        return Whitespace().Replace(text, " ").Trim();
    }

    private static List<Socketable> ReadSocketables(JsonElement root) =>
        root.TryGetProperty("socketable", out var array) && array.ValueKind == JsonValueKind.Array
            ? array.EnumerateArray().Where(m => m.ValueKind == JsonValueKind.Object)
                .Select(m => new Socketable(CleanText(Str(m, "Name") ?? ""), Int(m, "Level") ?? 1, CleanText(Str(m, "str") ?? "")))
                .Where(s => s.Name.Length > 0 && s.Text.Length > 0).ToList()
            : [];

    private static List<(string Key, int Count)> SectionsOf(JsonElement root) =>
        root.EnumerateObject()
            .Where(p => p.Value.ValueKind == JsonValueKind.Array && p.Value.GetArrayLength() > 0 && p.Value[0].ValueKind == JsonValueKind.Object)
            .Select(p => (p.Name, p.Value.EnumerateArray().Select(m => Str(m, "str") ?? Str(m, "Name") ?? "").Distinct().Count()))
            .ToList();

    private static List<AffixMod> ReadSection(JsonElement root, string key, AffixSource source, Func<AffixKind, string, string?>? ladderTag = null)
    {
        var list = new List<AffixMod>();
        if (!root.TryGetProperty(key, out var array) || array.ValueKind != JsonValueKind.Array)
            return list;
        foreach (var m in array.EnumerateArray())
        {
            var generation = Int(m, "ModGenerationTypeID");
            if (generation is not (1 or 2))
                continue;
            var text = CleanText(Str(m, "str") ?? "");
            var weight = Int(m, "DropChance");
            var kind = generation == 1 ? AffixKind.Prefix : AffixKind.Suffix;
            var template = ModPages.Template(text);
            list.Add(new AffixMod(
                CleanText(Str(m, "Name") ?? ""), Int(m, "Level") ?? 1, kind,
                Strings(m, "ModFamilyList"), weight > 1 ? weight : null, text, template, Strings(m, "fossil_no"), source,
                ladderTag?.Invoke(kind, template))
            {
                PerfectEssence = key == "perfect_essence",
                Alloy = m.TryGetProperty("IsAlloy", out var alloy) && alloy.ValueKind == JsonValueKind.True,
                Category = key,
            });
        }
        return list;
    }

    private static string? Str(JsonElement e, string name) =>
        e.TryGetProperty(name, out var v) && v.ValueKind == JsonValueKind.String ? v.GetString() : null;

    private static int? Int(JsonElement e, string name)
    {
        if (!e.TryGetProperty(name, out var v))
            return null;
        if (v.ValueKind == JsonValueKind.Number && v.TryGetInt32(out var n))
            return n;
        return v.ValueKind == JsonValueKind.String && int.TryParse(v.GetString(), out var s) ? s : null;
    }

    private static List<string> Strings(JsonElement e, string name) =>
        e.TryGetProperty(name, out var v) && v.ValueKind == JsonValueKind.Array
            ? v.EnumerateArray().Where(x => x.ValueKind == JsonValueKind.String).Select(x => x.GetString()!).ToList()
            : [];

    [GeneratedRegex(@"<br\s*/?>", RegexOptions.IgnoreCase)]
    private static partial Regex LineBreak();

    [GeneratedRegex("<[^>]+>")]
    private static partial Regex Tag();

    [GeneratedRegex(@"\s+")]
    private static partial Regex Whitespace();
}
