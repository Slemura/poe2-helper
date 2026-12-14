using System.Windows;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;

namespace PoeHelper.App;

public partial class App : System.Windows.Application
{
    private IHost? _host;

    protected override void OnStartup(StartupEventArgs e)
    {
        base.OnStartup(e);
        AppPaths.ImportLegacyData();
        AppLog.Info($"PoE Helper {typeof(App).Assembly.GetName().Version} started");

        DispatcherUnhandledException += (_, args) =>
        {
            AppLog.Error("Unhandled UI exception", args.Exception);
            args.Handled = true;
        };
        // A background thread's exception ends the process: logged first, so a crash leaves a trace.
        AppDomain.CurrentDomain.UnhandledException += (_, args) =>
            AppLog.Error($"Unhandled exception, the app closes: {args.ExceptionObject}");
        TaskScheduler.UnobservedTaskException += (_, args) =>
        {
            AppLog.Error("Unobserved task exception", args.Exception);
            args.SetObserved();
        };

        if (Array.IndexOf(e.Args, "--render-plates") is var r and >= 0)
        {
            PlateSamples.Render(e.Args.Length > r + 1 ? e.Args[r + 1] : ".");
            Shutdown(0);
            return;
        }

        _host = AppHost.Build(AppLog.Sink);
        var window = _host.Services.GetRequiredService<MainWindow>();
        MainWindow = window;
        // UI tests (--background) run while the user works: the window stays unfocused behind other windows
        // (it still renders, PrintWindow and UI Automation work).
        var bench = e.Args.Contains("--background");
        if (bench)
        {
            // A maximized window cannot be shown without activation: use a normal window of the work area size.
            if (window.WindowState == WindowState.Maximized)
            {
                var area = SystemParameters.WorkArea;
                window.WindowState = WindowState.Normal;
                window.SizeToContent = SizeToContent.Manual;
                (window.Left, window.Top, window.Width, window.Height) = (area.Left, area.Top, area.Width, area.Height);
            }
            window.ShowActivated = false;
        }
        window.Show();
        if (bench)
            SendToBack(new System.Windows.Interop.WindowInteropHelper(window).Handle);
    }

    [System.Runtime.InteropServices.DllImport("user32.dll")]
    private static extern bool SetWindowPos(IntPtr hWnd, IntPtr after, int x, int y, int cx, int cy, uint flags);

    private static void SendToBack(IntPtr hwnd) => SetWindowPos(hwnd, new IntPtr(1), 0, 0, 0, 0, 0x0001 | 0x0002 | 0x0010);

    protected override void OnExit(ExitEventArgs e)
    {
        AppLog.Info("Exit");
        _host?.Dispose();
        base.OnExit(e);
    }
}
