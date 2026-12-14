using System.Text;

namespace PoeHelper.Infrastructure.Zones;

public sealed class ClientLogTail : IDisposable
{
    private const int TailBytes = 256 * 1024;
    private readonly Func<string?> _locate;
    private readonly CancellationTokenSource _stop = new();
    private string? _path;
    private long _position;
    private readonly StringBuilder _partial = new();
    private int _disposed;

    public TimeSpan Poll { get; init; } = TimeSpan.FromMilliseconds(500);

    public event Action<AreaEntered>? AreaEntered;

    public event Action<string?>? LogChanged;

    public string? LogPath => _path;

    public ClientLogTail(Func<string?> locate) => _locate = locate;

    public void Start() => _ = Task.Run(RunAsync);

    private async Task RunAsync()
    {
        while (!_stop.IsCancellationRequested)
        {
            try
            {
                if (_path == null || !File.Exists(_path))
                {
                    if (_path != null)
                        LogChanged?.Invoke(_path = null);
                    if (_locate() is { } found)
                    {
                        _path = found;
                        LogChanged?.Invoke(found);
                        ReadInitial();
                    }
                    else
                    {
                        await Task.Delay(TimeSpan.FromSeconds(5), _stop.Token);
                        continue;
                    }
                }
                ReadNew();
            }
            catch (OperationCanceledException)
            {
                return;
            }
            catch (IOException)
            {
            }
            try
            {
                await Task.Delay(Poll, _stop.Token);
            }
            catch (OperationCanceledException)
            {
                return;
            }
        }
    }

    private FileStream Open() => new(_path!, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);

    private void ReadInitial()
    {
        using var file = Open();
        var start = Math.Max(0, file.Length - TailBytes);
        file.Seek(start, SeekOrigin.Begin);
        var bytes = new byte[file.Length - start];
        file.ReadExactly(bytes);
        _position = file.Length;
        _partial.Clear();
        var last = Encoding.UTF8.GetString(bytes).Split('\n').Select(Domain.Zones.AreaEntered.Parse).LastOrDefault(a => a != null);
        if (last != null)
            AreaEntered?.Invoke(last with { Initial = true });
    }

    private void ReadNew()
    {
        using var file = Open();
        if (file.Length < _position)
        {
            _position = 0;
            _partial.Clear();
        }
        if (file.Length == _position)
            return;
        file.Seek(_position, SeekOrigin.Begin);
        var bytes = new byte[file.Length - _position];
        file.ReadExactly(bytes);
        _position = file.Length;
        _partial.Append(Encoding.UTF8.GetString(bytes));
        var text = _partial.ToString();
        var end = text.LastIndexOf('\n');
        if (end < 0)
            return;
        _partial.Clear().Append(text[(end + 1)..]);
        foreach (var line in text[..end].Split('\n'))
            if (Domain.Zones.AreaEntered.Parse(line) is { } area)
                AreaEntered?.Invoke(area);
    }

    // Safe to call twice (the main window and the DI container both dispose the zone controller on exit).
    // The token source is only cancelled, not disposed: the polling loop may still read its token after this
    // returns, and a source without a timer holds nothing that needs releasing.
    public void Dispose()
    {
        if (Interlocked.Exchange(ref _disposed, 1) == 0)
            _stop.Cancel();
    }
}
