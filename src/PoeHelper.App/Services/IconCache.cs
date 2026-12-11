using System.Collections.Concurrent;
using System.IO;
using System.Net.Http;
using System.Security.Cryptography;
using System.Text;
using System.Windows.Media.Imaging;

namespace PoeHelper.App.Services;

// Downloaded from the game CDN once into %LOCALAPPDATA%\PoeHelper\icons; until then plates name the currency in text.
public sealed class IconCache : IDisposable
{
    private static readonly HttpClient Http = new() { Timeout = TimeSpan.FromSeconds(15) };
    private readonly ConcurrentDictionary<string, BitmapImage> _loaded = new();
    private readonly ConcurrentDictionary<string, bool> _pending = new();
    private readonly string _dir = AppPaths.Icons;
    private readonly ConcurrentDictionary<string, BitmapImage> _web = new();
    private readonly ConcurrentDictionary<string, List<Action<BitmapImage>>> _webWaiting = new();
    // Fast scrolling of the price list may request hundreds of images.
    private readonly SemaphoreSlim _webSlots = new(4);
    // Item icons with no file on disk and no URL: not checked on disk again on every rebuild of the craft tab.
    private readonly ConcurrentDictionary<string, bool> _noFile = new();
    private static readonly HashSet<char> InvalidFileChars = [.. Path.GetInvalidFileNameChars()];

    static IconCache() => Http.DefaultRequestHeaders.UserAgent.ParseAdd("poe-price-dev/0.1");

    // Raised on a background thread.
    public event Action? Loaded;

    public BitmapImage? Get(string game, string unit) => _loaded.TryGetValue(Key(game, unit), out var image) ? image : null;

    public void Prefetch(string game, IReadOnlyDictionary<string, string> urls)
    {
        foreach (var (unit, url) in urls)
        {
            var key = Key(game, unit);
            if (_loaded.ContainsKey(key) || !_pending.TryAdd(key, true))
                continue;
            _ = Task.Run(async () =>
            {
                try
                {
                    var file = Path.Combine(_dir, key + ".png");
                    if (!File.Exists(file))
                    {
                        Directory.CreateDirectory(_dir);
                        await File.WriteAllBytesAsync(file, await Http.GetByteArrayAsync(url));
                    }
                    var image = new BitmapImage();
                    image.BeginInit();
                    image.CacheOption = BitmapCacheOption.OnLoad;
                    image.UriSource = new Uri(file);
                    image.EndInit();
                    image.Freeze();
                    _loaded[key] = image;
                    Loaded?.Invoke();
                }
                catch (Exception e)
                {
                    AppLog.Error($"Icon {key} could not be loaded", e);
                }
                finally
                {
                    _pending.TryRemove(key, out _);
                }
            });
        }
    }

    // Returns null and loads in the background (disk or the price index URL), then raises Loaded.
    public BitmapImage? GetItem(string game, string name, string? url)
    {
        var unit = "item-" + string.Concat(name.Select(c => InvalidFileChars.Contains(c) ? '_' : c));
        if (Get(game, unit) is { } image)
            return image;
        // Without a URL (prices not loaded yet) only a file already on disk is used.
        var key = Key(game, unit);
        if (url == null && (_noFile.ContainsKey(key) || !File.Exists(Path.Combine(_dir, key + ".png"))))
        {
            _noFile[key] = true;
            return null;
        }
        Prefetch(game, new Dictionary<string, string> { [unit] = url ?? "" });
        return null;
    }

    // Decoded straight to decodeHeight: the image is shared between rows and not rescaled while scrolling.
    // onLoaded runs on a background thread.
    public BitmapImage? GetWeb(string url, int decodeHeight, Action<BitmapImage> onLoaded)
    {
        if (_web.TryGetValue(url, out var image))
            return image;
        var first = false;
        _webWaiting.AddOrUpdate(url, _ =>
        {
            first = true;
            return [onLoaded];
        }, (_, list) =>
        {
            lock (list)
                list.Add(onLoaded);
            return list;
        });
        if (first)
            _ = Task.Run(() => LoadWebAsync(url, decodeHeight));
        return null;
    }

    private async Task LoadWebAsync(string url, int decodeHeight)
    {
        await _webSlots.WaitAsync();
        try
        {
            var dir = Path.Combine(_dir, "web");
            var file = Path.Combine(dir, Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(url)))[..20] + ".png");
            if (!File.Exists(file))
            {
                Directory.CreateDirectory(dir);
                var bytes = await Http.GetByteArrayAsync(url);
                await File.WriteAllBytesAsync(file, bytes);
            }
            var image = new BitmapImage();
            image.BeginInit();
            image.CacheOption = BitmapCacheOption.OnLoad;
            image.DecodePixelHeight = decodeHeight;
            image.UriSource = new Uri(file);
            image.EndInit();
            image.Freeze();
            _web[url] = image;
            if (_webWaiting.TryRemove(url, out var waiting))
                lock (waiting)
                    foreach (var callback in waiting)
                        callback(image);
        }
        catch (Exception e)
        {
            // Failed: the next request retries.
            _webWaiting.TryRemove(url, out _);
            AppLog.Error($"Image {url} could not be loaded", e);
        }
        finally
        {
            _webSlots.Release();
        }
    }

    private static string Key(string game, string unit) => $"{game}-{unit}";

    public void Dispose() => _webSlots.Dispose();
}
