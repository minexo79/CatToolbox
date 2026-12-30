using System.Runtime.InteropServices;
using CatToolBox.Core.Desktop;

namespace CatToolBox.App.Services;

/// <summary>
/// What the floating button asks Windows: monitors, window rectangles, the cursor. All values are in the same pixels,
/// so nothing here converts DPI.
/// </summary>
internal static class NativeScreens
{
    private const int GwlStyle = -16, GwlExStyle = -20;
    private const int WsCaption = 0x00C00000, WsMaximize = 0x01000000, WsExToolWindow = 0x80;
    private const uint SwpNoSize = 0x1, SwpNoMove = 0x2, SwpNoActivate = 0x10;
    private static readonly nint HwndTopmost = -1;

    public static IReadOnlyList<ScreenArea> All()
    {
        var screens = new List<ScreenArea>();
        EnumDisplayMonitors(0, 0, (monitor, _, _, _) =>
        {
            if (TryInfo(monitor, out var info))
                screens.Add(new ScreenArea(info.Device, ToPixels(info.Work), (info.Flags & 1) != 0));
            return true;
        }, 0);
        return screens;
    }

    public static PixelRect WindowRect(nint window)
        => GetWindowRect(window, out var rect) ? ToPixels(rect) : default;

    public static (int X, int Y) Cursor() => GetCursorPos(out var point) ? (point.X, point.Y) : default;

    public static (int X, int Y) DragThreshold() => (GetSystemMetrics(68), GetSystemMetrics(69));

    public static void Move(nint window, int x, int y)
        => SetWindowPos(window, 0, x, y, 0, 0, SwpNoSize | SwpNoActivate | 0x4 /* keep z-order */);

    public static void BringToTop(nint window)
        => SetWindowPos(window, HwndTopmost, 0, 0, 0, 0, SwpNoMove | SwpNoSize | SwpNoActivate);

    /// <summary>Keeps the window out of Alt+Tab.</summary>
    public static void MakeToolWindow(nint window)
        => SetWindowLong(window, GwlExStyle, GetWindowLong(window, GwlExStyle) | WsExToolWindow);

    /// <summary>A menu closes on an outside click only while its process is in the foreground.</summary>
    public static void TakeForeground(nint window) => SetForegroundWindow(window);

    /// <summary>Whether the foreground window is full screen on the monitor that holds <paramref name="window"/>.</summary>
    public static bool FullscreenOver(nint window)
    {
        var front = GetForegroundWindow();
        if (front == 0 || front == window || front == GetShellWindow())
            return false;

        var name = new char[64];
        var className = new string(name, 0, GetClassName(front, name, name.Length));
        if (className is "Progman" or "WorkerW" or "Shell_TrayWnd")
            return false;

        var monitor = MonitorFromWindow(window, 2 /* nearest */);
        if (MonitorFromWindow(front, 2) != monitor || !TryInfo(monitor, out var info))
            return false;

        var style = GetWindowLong(front, GwlStyle);
        var maximized = (style & WsMaximize) != 0 && (style & WsCaption) == WsCaption;
        return FloatingPlacement.IsFullscreen(WindowRect(front), ToPixels(info.Monitor), maximized);
    }

    private static bool TryInfo(nint monitor, out MonitorInfo info)
    {
        info = new MonitorInfo { Size = Marshal.SizeOf<MonitorInfo>() };
        return GetMonitorInfo(monitor, ref info);
    }

    private static PixelRect ToPixels(Rect r) => new(r.Left, r.Top, r.Right - r.Left, r.Bottom - r.Top);

    [StructLayout(LayoutKind.Sequential)]
    private struct Rect { public int Left, Top, Right, Bottom; }

    [StructLayout(LayoutKind.Sequential)]
    private struct Point { public int X, Y; }

    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
    private struct MonitorInfo
    {
        public int Size;
        public Rect Monitor, Work;
        public uint Flags;
        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 32)] public string Device;
    }

    private delegate bool MonitorProc(nint monitor, nint hdc, nint rect, nint data);

    [DllImport("user32.dll")] private static extern bool EnumDisplayMonitors(nint hdc, nint clip, MonitorProc callback, nint data);
    [DllImport("user32.dll", CharSet = CharSet.Unicode)] private static extern bool GetMonitorInfo(nint monitor, ref MonitorInfo info);
    [DllImport("user32.dll")] private static extern nint MonitorFromWindow(nint window, uint flags);
    [DllImport("user32.dll")] private static extern bool GetWindowRect(nint window, out Rect rect);
    [DllImport("user32.dll")] private static extern bool GetCursorPos(out Point point);
    [DllImport("user32.dll")] private static extern int GetSystemMetrics(int index);
    [DllImport("user32.dll")] private static extern bool SetWindowPos(nint window, nint after, int x, int y, int cx, int cy, uint flags);
    [DllImport("user32.dll")] private static extern int GetWindowLong(nint window, int index);
    [DllImport("user32.dll")] private static extern int SetWindowLong(nint window, int index, int value);
    [DllImport("user32.dll")] private static extern bool SetForegroundWindow(nint window);
    [DllImport("user32.dll")] private static extern nint GetForegroundWindow();
    [DllImport("user32.dll")] private static extern nint GetShellWindow();
    [DllImport("user32.dll", CharSet = CharSet.Unicode)] private static extern int GetClassName(nint window, char[] name, int max);
}
