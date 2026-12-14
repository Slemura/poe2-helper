using System.Text;
using System.Text.Json;
using PoeHelper.Infrastructure.Http;

namespace PoeHelper.Infrastructure.Poe2Db;

public static class Poe2DbClient
{

    private static readonly HttpClient Http = HttpClients.Create(TimeSpan.FromSeconds(30));
    private static readonly SemaphoreSlim OnePageAtATime = new(1);

    // language: "us" (English) or a poe2db language ("ru"); the pages list the same mods in the same order.
    public static async Task<ModPool> LoadModsAsync(string page, string cacheDir, TimeSpan maxAge, string language = "us",
        CancellationToken ct = default)
    {
        Directory.CreateDirectory(cacheDir);
        var file = Path.Combine(cacheDir, language == "us" ? page + ".json" : $"{page}.{language}.json");
        if (File.Exists(file) && DateTime.UtcNow - File.GetLastWriteTimeUtc(file) < maxAge)
            return await ReadCachedAsync(page, file, ct);

        try
        {
            var html = await GetPageAsync(page, language, ct);
            var json = ExtractModsView(html) ?? throw new InvalidDataException($"poe2db {page}: the page has no ModsView");
            var pool = Poe2DbModParser.Parse(page, json, DateTime.UtcNow);
            await File.WriteAllTextAsync(file, json, ct);
            return pool;
        }
        catch (Exception) when (File.Exists(file) && !ct.IsCancellationRequested)
        {
            return await ReadCachedAsync(page, file, ct);
        }
    }

    public static async Task<string> GetPageAsync(string page, string language = "us", CancellationToken ct = default)
    {
        await OnePageAtATime.WaitAsync(ct);
        try
        {
            return await Http.GetStringAsync($"https://poe2db.tw/{language}/{page}", ct);
        }
        finally
        {
            OnePageAtATime.Release();
        }
    }

    public static string? ExtractModsView(string html)
    {
        const string marker = "new ModsView(";
        var start = html.IndexOf(marker, StringComparison.Ordinal);
        if (start < 0)
            return null;
        var bytes = Encoding.UTF8.GetBytes(html[(start + marker.Length)..]);
        var reader = new Utf8JsonReader(bytes);
        using var doc = JsonDocument.ParseValue(ref reader);
        return Encoding.UTF8.GetString(bytes, 0, (int)reader.BytesConsumed);
    }

    private static async Task<ModPool> ReadCachedAsync(string page, string file, CancellationToken ct) =>
        Poe2DbModParser.Parse(page, await File.ReadAllTextAsync(file, ct), File.GetLastWriteTimeUtc(file));
}
