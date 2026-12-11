using System.Net;
using System.Text.Json;
using System.Text.RegularExpressions;
using PoeHelper.Domain.Levelling;

namespace PoeHelper.Infrastructure.Poe2Db;

// Base types of an item class page (poe2db.tw/us/One_Hand_Swords): name, required level (= drop level) and properties.
public static partial class Poe2DbBases
{
    // Made by runeforging a dropped base with Verisium, never dropped themselves.
    private static readonly string[] NotDropped = ["Runeforged ", "Runemastered "];

    public static IReadOnlyList<BaseItem> Parse(string html)
    {
        var bases = new List<BaseItem>();
        var seen = new HashSet<string>(StringComparer.Ordinal);
        foreach (Match block in Block().Matches(html))
        {
            var name = WebUtility.HtmlDecode(block.Groups["name"].Value).Trim();
            if (NotDropped.Any(p => name.StartsWith(p, StringComparison.Ordinal)) || !seen.Add(name))
                continue;
            var body = block.Groups["body"].Value;
            // Starting bases (Shortsword, Iron Ring) have no requirements line: they drop from level 1.
            var level = RequiredLevel().Match(body) is { Success: true } m ? int.Parse(m.Groups[1].Value) : 1;
            var properties = Property().Matches(body).Select(p => Clean(p.Groups[1].Value)).Where(p => p.Length > 0).ToList();
            bases.Add(new BaseItem(name, level, properties));
        }
        return bases;
    }

    public static async Task<IReadOnlyList<BaseItem>> LoadAsync(string page, string cacheDir, TimeSpan maxAge, CancellationToken ct = default)
    {
        Directory.CreateDirectory(cacheDir);
        var file = Path.Combine(cacheDir, page + ".bases.json");
        if (File.Exists(file) && DateTime.UtcNow - File.GetLastWriteTimeUtc(file) < maxAge && await ReadAsync(file, ct) is { Count: > 0 } cached)
            return cached;
        try
        {
            var bases = Parse(await Poe2DbClient.GetPageAsync(page, ct: ct));
            if (bases.Count == 0)
                throw new InvalidDataException($"poe2db {page}: the page lists no base types");
            await File.WriteAllTextAsync(file, JsonSerializer.Serialize(bases), ct);
            return bases;
        }
        catch (Exception) when (File.Exists(file) && !ct.IsCancellationRequested)
        {
            return await ReadAsync(file, ct) ?? [];
        }
    }

    private static async Task<List<BaseItem>?> ReadAsync(string file, CancellationToken ct)
    {
        try
        {
            return JsonSerializer.Deserialize<List<BaseItem>>(await File.ReadAllTextAsync(file, ct));
        }
        catch (JsonException)
        {
            return null;
        }
    }

    private static string Clean(string html) => Spaces().Replace(WebUtility.HtmlDecode(Tag().Replace(html, "")), " ").Trim();

    [GeneratedRegex("""<div class="flex-grow-1 ms-2"><a class="whiteitem[^"]*"[^>]*>(?<name>[^<]+)</a>(?<body>.*?)</div></div></div></div>""", RegexOptions.Singleline)]
    private static partial Regex Block();

    [GeneratedRegex("""class="requirements">.*?Level (\d+)""", RegexOptions.Singleline)]
    private static partial Regex RequiredLevel();

    [GeneratedRegex("""<div class="property">(.*?)</div>""", RegexOptions.Singleline)]
    private static partial Regex Property();

    [GeneratedRegex("<[^>]+>")]
    private static partial Regex Tag();

    [GeneratedRegex(@"\s+")]
    private static partial Regex Spaces();
}
