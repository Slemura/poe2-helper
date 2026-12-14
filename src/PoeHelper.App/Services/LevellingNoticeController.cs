using System.Windows.Threading;

namespace PoeHelper.App.Services;

// Shows the levelling notice over PoE 2 for a while. The time runs only while the game is in front, so a notice
// raised behind another window is still seen when the player comes back.
public sealed class LevellingNoticeController : IDisposable
{
    private static readonly TimeSpan ShowFor = TimeSpan.FromSeconds(12);
    private static readonly TimeSpan Tick = TimeSpan.FromMilliseconds(250);

    private readonly DispatcherTimer _timer = new() { Interval = Tick };
    private LevellingNotice? _window;
    private TimeSpan _left;

    public LevellingNoticeController() => _timer.Tick += (_, _) => Update();

    public void Show(int areaLevel, IReadOnlyList<LevellingNoticeLine> lines)
    {
        if (_window == null)
        {
            _window = new LevellingNotice();
            // Closed with the app's windows on exit: nothing left to close then.
            _window.Closed += (_, _) => _window = null;
            _window.Prepare();
        }
        _window.Fill(areaLevel, lines);
        _left = ShowFor;
        _timer.Start();
        Update();
    }

    public void Hide()
    {
        _left = TimeSpan.Zero;
        _timer.Stop();
        _window?.HideNotice();
    }

    public void Dispose()
    {
        _timer.Stop();
        _window?.Close();
    }

    private void Update()
    {
        if (_window == null)
            return;
        if (_left <= TimeSpan.Zero)
        {
            Hide();
            return;
        }
        if (GameWindow.FromForeground() is not { Game: "poe2" } game || Native.IsIconic(game.Hwnd) || game.Width <= 0)
        {
            _window.HideNotice();
            return;
        }
        _window.ShowOver(game.Screen);
        _left -= Tick;
    }
}
