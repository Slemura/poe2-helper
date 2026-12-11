using System.Globalization;
using System.Net;
using System.Text.RegularExpressions;

namespace PoeHelper.Infrastructure.Poe2Db;

public static class Poe2DbFarmMods
{

    public static string PageOf(FarmItemKind item) => item == FarmItemKind.Waystone ? "Waystones" : "Tablet";

    private static readonly string[] Sections = ["Waystones Mods", "Desecrated Waystone Mods", "Precursor Towers Mods"];

    // Waystone reward lines: in game they add up into the waystone properties.
    private static readonly HashSet<string> RewardTemplates =
    [
        "#% more Waystones found in Area",
        "#% increased Waystones found in Area",
        "#% more Rarity of Items found in this Area",
        "#% more Pack size",
        "Monsters have #% more Effectiveness",
        "#% more Magic and Rare Monsters",
        "#% increased Rare Monsters",
        "Rare Monsters have #% more chance of Monster Modifiers",
    ];

    // Falls back to the stale cache on network errors.
    public static async Task<FarmModPool> LoadAsync(FarmItemKind item, string cacheDir, TimeSpan maxAge, CancellationToken ct = default)
    {
        var (tables, fetchedAt) = await TablesAsync(item, "us", cacheDir, maxAge, ct);
        return Parse(item, tables, fetchedAt);
    }

    // Mod lines of the client's language paired with the English ones; poe2db lists the same rows in both.
    public static async Task<FarmLocale> LoadLocaleAsync(FarmItemKind item, string language, string cacheDir, TimeSpan maxAge,
        CancellationToken ct = default)
    {
        var (local, localAt) = await TablesAsync(item, language, cacheDir, maxAge, ct);
        var (english, englishAt) = await TablesAsync(item, "us", cacheDir, maxAge, ct);
        // Rows are paired by position: both pages from the same day, or a patch between them could shift the rows.
        if (Math.Abs((localAt - englishAt).TotalHours) > 12)
            (english, _) = await TablesAsync(item, "us", cacheDir, TimeSpan.Zero, ct);
        return new FarmLocale(PairLines(english, local));
    }

    private static async Task<(string Tables, DateTime FetchedAt)> TablesAsync(FarmItemKind item, string language, string cacheDir,
        TimeSpan maxAge, CancellationToken ct)
    {
        Directory.CreateDirectory(cacheDir);
        var page = PageOf(item);
        var file = Path.Combine(cacheDir, language == "us" ? page + ".farm.html" : $"{page}.farm.{language}.html");
        if (File.Exists(file) && DateTime.UtcNow - File.GetLastWriteTimeUtc(file) < maxAge)
            return (await File.ReadAllTextAsync(file, ct), File.GetLastWriteTimeUtc(file));
        try
        {
            var html = await Poe2DbClient.GetPageAsync(page, language, ct);
            var tables = ExtractTables(html);
            if (Rows(tables).Count == 0)
                throw new InvalidDataException($"poe2db {language}/{page}: no mod tables found");
            await File.WriteAllTextAsync(file, tables, ct);
            return (tables, DateTime.UtcNow);
        }
        catch (Exception) when (File.Exists(file) && !ct.IsCancellationRequested)
        {
            return (await File.ReadAllTextAsync(file, ct), File.GetLastWriteTimeUtc(file));
        }
    }

    // Section titles on poe2db's Russian pages (2026-12); "Desecrated Waystone Mods" is not translated there.
    private static readonly Dictionary<string, string> LocalSections = new(StringComparer.Ordinal)
    {
        ["\u041f\u0443\u0442\u0435\u0432\u044b\u0435 \u043a\u0430\u043c\u043d\u0438 Mods"] = "Waystones Mods",
        ["\u0411\u0430\u0448\u043d\u0438 \u041f\u0440\u0435\u0434\u0442\u0435\u0447 Mods"] = "Precursor Towers Mods",
    };

    // Sections keep their English titles whatever the page language.
    public static string ExtractTables(string html)
    {
        var parts = new List<string>();
        foreach (var section in Sections)
        {
            var title = LocalSections.FirstOrDefault(p => p.Value == section && html.Contains($"card-header\">{p.Key} /", StringComparison.Ordinal)).Key ?? section;
            var start = html.IndexOf($"card-header\">{title} /", StringComparison.Ordinal);
            if (start < 0)
                continue;
            var body = html.IndexOf("<tbody", start, StringComparison.Ordinal);
            var end = body < 0 ? -1 : html.IndexOf("</tbody>", body, StringComparison.Ordinal);
            if (end < 0)
                continue;
            parts.Add($"<h5>{section}</h5>\n{html[body..(end + "</tbody>".Length)]}");
        }
        return string.Join("\n", parts);
    }

    // Visible lines of the same rows of the same sections; rows whose line counts differ are skipped.
    public static IEnumerable<(string English, string Local)> PairLines(string englishTables, string localTables)
    {
        var english = Rows(englishTables);
        var local = Rows(localTables);
        foreach (var (section, rows) in english)
        {
            if (!local.TryGetValue(section, out var other) || other.Count != rows.Count)
                continue;
            for (var i = 0; i < rows.Count; i++)
                if (rows[i].Count == other[i].Count)
                    for (var j = 0; j < rows[i].Count; j++)
                        yield return (rows[i][j], other[i][j]);
        }
    }

    private static Dictionary<string, List<List<string>>> Rows(string tables)
    {
        var result = new Dictionary<string, List<List<string>>>();
        foreach (Match section in Regex.Matches(tables, @"<h5>(?<name>[^<]+)</h5>\s*(?<body><tbody.*?</tbody>)", RegexOptions.Singleline))
        {
            var rows = new List<List<string>>();
            foreach (Match row in Regex.Matches(section.Groups["body"].Value, @"<tr>(.*?)</tr>", RegexOptions.Singleline))
            {
                var cells = Regex.Matches(row.Groups[1].Value, @"<td>(.*?)</td>", RegexOptions.Singleline).Select(c => c.Groups[1].Value).ToList();
                rows.Add(cells.Count < 3 ? [] : Regex.Split(cells[2], @"<br\s*/?>")
                    .Where(part => !part.Contains("class=\"secondary\"", StringComparison.Ordinal))
                    .Select(CellText).Where(t => t.Length > 0).ToList());
            }
            result[section.Groups["name"].Value] = rows;
        }
        return result;
    }

    public static FarmModPool Parse(FarmItemKind item, string tables, DateTime fetchedAt)
    {
        var rows = new List<(string Section, string First, AffixKind Kind, List<string> Visible, List<FarmReward> Rewards)>();
        foreach (Match section in Regex.Matches(tables, @"<h5>(?<name>[^<]+)</h5>\s*(?<body><tbody.*?</tbody>)", RegexOptions.Singleline))
        {
            var name = section.Groups["name"].Value;
            if (item == FarmItemKind.Waystone ? name == "Precursor Towers Mods" : name != "Precursor Towers Mods")
                continue;
            foreach (Match row in Regex.Matches(section.Groups["body"].Value, @"<tr>(.*?)</tr>", RegexOptions.Singleline))
            {
                var cells = Regex.Matches(row.Groups[1].Value, @"<td>(.*?)</td>", RegexOptions.Singleline).Select(c => c.Groups[1].Value).ToList();
                if (cells.Count < 3 || CellText(cells[1]) is not ("Prefix" or "Suffix") || cells[2].Trim().Length == 0)
                    continue;
                var visible = new List<string>();
                var rewards = new List<FarmReward>();
                foreach (var part in Regex.Split(cells[2], @"<br\s*/?>"))
                {
                    var hidden = part.Contains("class=\"secondary\"", StringComparison.Ordinal);
                    var text = CellText(part);
                    if (text.Length == 0)
                        continue;
                    if (hidden)
                    {
                        // Hidden stat: "map pack size +% final from map [16]".
                        if (Regex.Match(text, @"^(?<stat>.+?)\s*\[(?<v>-?\d+(?:\.\d+)?)\]$") is { Success: true } s)
                            rewards.Add(new FarmReward(s.Groups["stat"].Value, Number(s.Groups["v"].Value)));
                    }
                    else if (RewardTemplates.Contains(FarmMods.Template(text)) && FirstNumber(text) is { } value)
                        rewards.Add(new FarmReward(FarmMods.Template(text), value));
                    else
                        visible.Add(text);
                }
                if (visible.Count == 0)
                    continue;
                rows.Add((name, CellText(cells[0]), CellText(cells[1]) == "Prefix" ? AffixKind.Prefix : AffixKind.Suffix, visible, rewards));
            }
        }

        // Rows with the same templates are tiers of one mod, listed weakest first.
        var mods = new List<FarmMod>();
        foreach (var group in rows.GroupBy(r => (r.Section, r.Kind, Key: FarmMods.KeyOf(r.Visible))))
        {
            var first = group.First();
            var desecrated = first.Section.StartsWith("Desecrated", StringComparison.Ordinal);
            var templates = first.Visible.Select(FarmMods.Template).ToList();
            mods.Add(new FarmMod(
                item, group.Key.Kind, desecrated, desecrated ? first.First : null,
                item == FarmItemKind.Tablet ? FarmMods.TabletOf(string.Join(" ", first.Visible)) : null,
                group.Key.Key, templates, group.Select(r => new FarmModTier(r.Visible, r.Rewards)).ToList()));
        }
        return new FarmModPool { Item = item, Mods = mods, FetchedAt = fetchedAt };
    }

    private static string CellText(string html)
    {
        var text = Regex.Replace(html, "<[^>]+>", "");
        // poe2db puts an em dash inside span.ndash; we use an en dash everywhere.
        text = WebUtility.HtmlDecode(text).Replace('—', '–');
        return Regex.Replace(text, @"\s+", " ").Trim();
    }

    private static double? FirstNumber(string text) =>
        Regex.Match(text, @"-?\d+(?:\.\d+)?") is { Success: true } m ? Number(m.Value) : null;

    private static double Number(string s) => double.Parse(s, CultureInfo.InvariantCulture);
}
