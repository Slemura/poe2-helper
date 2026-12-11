namespace PoeHelper.App.Overlays;

// Window styles shared by the overlays: click-through, never takes focus, layered for transparency.
// A tool window is also skipped by OBS's "Window Capture" list, so for recording the tool flag is dropped.
// The window still stays out of the taskbar and Alt+Tab: WPF gives a ShowInTaskbar="False" window a hidden owner.
internal static class OverlayWindow
{
    public static void Apply(IntPtr hwnd, bool capturable)
    {
        if (hwnd == IntPtr.Zero)
            return;
        var style = (long)Native.GetWindowLongPtr(hwnd, Native.GWL_EXSTYLE);
        style |= Native.WS_EX_TRANSPARENT | Native.WS_EX_NOACTIVATE | Native.WS_EX_LAYERED;
        style = capturable ? style & ~Native.WS_EX_TOOLWINDOW : style | Native.WS_EX_TOOLWINDOW;
        Native.SetWindowLongPtr(hwnd, Native.GWL_EXSTYLE, new IntPtr(style));
        Native.SetWindowPos(hwnd, IntPtr.Zero, 0, 0, 0, 0,
            Native.SWP_NOMOVE | Native.SWP_NOSIZE | Native.SWP_NOZORDER | Native.SWP_NOACTIVATE | Native.SWP_FRAMECHANGED);
    }
}
