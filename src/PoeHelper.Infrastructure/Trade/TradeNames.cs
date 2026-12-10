using System.Text.Json;
using PoeHelper.Application.Ports;
using PoeHelper.Infrastructure.Http;

namespace PoeHelper.Infrastructure.Trade;

// Local item names from the official trade site, which serves the same data in English (www.) and in each client language
// ({language}.pathofexile.com), checked 2026-12:
// api/trade[2]/data/static - exchange items with ids, so the two languages match by id;
// api/trade[2]/data/items - groups of base types and uniques without ids, in the same order in both languages.
// The four files are cached on disk; an old cache is used when the site is down.
public sealed class TradeNamesSource(string cacheDir, TimeSpan maxAge) : ILocalNamesSource
{
    private static readonly HttpClient Http = HttpClients.Create(TimeSpan.FromSeconds(30));

    public async Task<LocalNames> LoadAsync(NinjaGame game, string language, CancellationToken ct)
    {
        var dir = Path.Combine(cacheDir, game.Id);
        Directory.CreateDirectory(dir);
        var api = game == NinjaGame.Poe2 ? "trade2" : "trade";
        var files = await Task.WhenAll(
            Fetch("www", "static"), Fetch(language, "static"), Fetch("www", "items"), Fetch(language, "items"));
        return TradeNames.Parse(language, files[0], files[1], files[2], files[3]);

        async Task<string> Fetch(string host, string kind)
        {
            var file = Path.Combine(dir, $"{(host == "www" ? "en" : host)}-{kind}.json");
            if (File.Exists(file) && DateTime.UtcNow - File.GetLastWriteTimeUtc(file) < maxAge)
                return await File.ReadAllTextAsync(file, ct);
            try
            {
                var json = await Http.GetStringAsync($"https://{host}.pathofexile.com/api/{api}/data/{kind}", ct);
                await File.WriteAllTextAsync(file, json, ct);
                return json;
            }
            catch (HttpRequestException) when (File.Exists(file))
            {
                return await File.ReadAllTextAsync(file, ct);
            }
        }
    }
}

public static class TradeNames
{
    // Base types of these groups are never priced (rare, magic and normal items); their uniques are.
    private static readonly HashSet<string> EquipmentGroups = ["accessory", "armour", "weapon", "flask", "jewel"];

    public static LocalNames Parse(string language, string staticEn, string staticLocal, string itemsEn, string itemsLocal)
    {
        var names = new LocalNames(language);
        var local = StaticTexts(staticLocal);
        foreach (var (id, english) in StaticTexts(staticEn))
            if (local.TryGetValue(id, out var text))
                names.AddItem(text, english);

        var localGroups = ItemGroups(itemsLocal);
        foreach (var (id, english) in ItemGroups(itemsEn))
        {
            if (!localGroups.TryGetValue(id, out var translated))
                continue;
            if (!EquipmentGroups.Contains(id))
                AddAligned(english.Bases, translated.Bases, names.AddItem);
            if (Aligned(english.Uniques, translated.Uniques))
            {
                for (var i = 0; i < english.Uniques.Count; i++)
                {
                    names.AddUnique(translated.Uniques[i].Name, english.Uniques[i].Name);
                    names.AddBase(translated.Uniques[i].Type, english.Uniques[i].Type);
                }
            }
        }
        names.Freeze();
        return names;
    }

    // Lists without ids match only by position: a group where one language has an extra entry is skipped.
    private static void AddAligned(List<string> english, List<string> local, Action<string, string> add)
    {
        if (english.Count != local.Count)
            return;
        for (var i = 0; i < english.Count; i++)
            add(local[i], english[i]);
    }

    // The same count and the same runs of one name (a unique on several bases) in both languages.
    private static bool Aligned(List<(string Name, string Type)> english, List<(string Name, string Type)> local)
    {
        if (english.Count != local.Count)
            return false;
        for (var i = 1; i < english.Count; i++)
            if ((english[i].Name == english[i - 1].Name) != (local[i].Name == local[i - 1].Name))
                return false;
        return true;
    }

    private static Dictionary<string, string> StaticTexts(string json)
    {
        using var doc = JsonDocument.Parse(json);
        var texts = new Dictionary<string, string>(StringComparer.Ordinal);
        foreach (var group in doc.RootElement.GetProperty("result").EnumerateArray())
            foreach (var entry in group.GetProperty("entries").EnumerateArray())
                if (Text(entry, "id") is { } id && Text(entry, "text") is { } text)
                    texts.TryAdd(id, text);
        return texts;
    }

    private sealed record Group(List<string> Bases, List<(string Name, string Type)> Uniques);

    private static Dictionary<string, Group> ItemGroups(string json)
    {
        using var doc = JsonDocument.Parse(json);
        var groups = new Dictionary<string, Group>(StringComparer.Ordinal);
        foreach (var group in doc.RootElement.GetProperty("result").EnumerateArray())
        {
            if (Text(group, "id") is not { } id || groups.ContainsKey(id))
                continue;
            var result = new Group([], []);
            foreach (var entry in group.GetProperty("entries").EnumerateArray())
            {
                if (Text(entry, "type") is not { } type)
                    continue;
                if (Text(entry, "name") is { } name)
                    result.Uniques.Add((name, type));
                else
                    result.Bases.Add(type);
            }
            groups[id] = result;
        }
        return groups;
    }

    private static string? Text(JsonElement e, string property) =>
        e.TryGetProperty(property, out var p) && p.ValueKind == JsonValueKind.String ? p.GetString() : null;
}
