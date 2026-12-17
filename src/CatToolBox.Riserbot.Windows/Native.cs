using System.Runtime.InteropServices;

namespace CatToolBox.Riserbot.Windows;

internal static class Native
{
    [StructLayout(LayoutKind.Sequential)] public struct POINT { public int X, Y; }

    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
    public struct PHYSICAL_MONITOR
    {
        public IntPtr hPhysicalMonitor;
        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 128)] public string szPhysicalMonitorDescription;
    }

    [StructLayout(LayoutKind.Sequential)]
    public struct INPUT { public uint type; public KEYBDINPUT ki; public long pad; }

    [StructLayout(LayoutKind.Sequential)]
    public struct KEYBDINPUT { public ushort wVk, wScan; public uint dwFlags, time; public IntPtr dwExtraInfo; }

    [DllImport("user32.dll")] public static extern IntPtr MonitorFromPoint(POINT pt, uint flags);
    [DllImport("user32.dll")] public static extern uint SendInput(uint n, INPUT[] inputs, int size);
    [DllImport("user32.dll")] public static extern bool LockWorkStation();
    [DllImport("powrprof.dll")] public static extern bool SetSuspendState(bool hibernate, bool force, bool disableWakeEvent);
    [DllImport("dxva2.dll")] public static extern bool GetNumberOfPhysicalMonitorsFromHMONITOR(IntPtr h, out uint count);
    [DllImport("dxva2.dll")] public static extern bool GetPhysicalMonitorsFromHMONITOR(IntPtr h, uint count, [Out] PHYSICAL_MONITOR[] monitors);
    [DllImport("dxva2.dll")] public static extern bool DestroyPhysicalMonitors(uint count, PHYSICAL_MONITOR[] monitors);
    [DllImport("dxva2.dll")] public static extern bool GetMonitorBrightness(IntPtr h, out uint min, out uint cur, out uint max);
    [DllImport("dxva2.dll")] public static extern bool SetMonitorBrightness(IntPtr h, uint value);

    private const uint KeyUp = 2, Extended = 1;

    public static INPUT Key(ushort vk, bool up) => new()
    {
        type = 1,
        ki = new KEYBDINPUT { wVk = vk, dwFlags = (up ? KeyUp : 0) | (IsExtended(vk) ? Extended : 0) },
    };

    private static bool IsExtended(ushort vk) => vk is 0x5B or (>= 0x21 and <= 0x28) or 0x2C or 0x2E;

    /// <summary>The virtual-key code of a name from <see cref="CatToolBox.Core.Riserbot.KeyCombo"/>; 0 for an unknown one.</summary>
    public static ushort VirtualKey(string name) => name switch
    {
        "ctrl" => 0x11, "shift" => 0x10, "alt" => 0x12, "win" => 0x5B,
        "enter" => 0x0D, "esc" => 0x1B, "tab" => 0x09, "space" => 0x20, "backspace" => 0x08, "delete" => 0x2E,
        "home" => 0x24, "end" => 0x23, "pageup" => 0x21, "pagedown" => 0x22,
        "left" => 0x25, "up" => 0x26, "right" => 0x27, "down" => 0x28, "printscreen" => 0x2C,
        "volumemute" => 0xAD, "volumedown" => 0xAE, "volumeup" => 0xAF,
        "medianext" => 0xB0, "mediaprev" => 0xB1, "mediaplaypause" => 0xB3,
        _ when name.Length == 1 && char.IsAsciiLetterLower(name[0]) => (ushort)char.ToUpperInvariant(name[0]),
        _ when name.Length == 1 && char.IsAsciiDigit(name[0]) => name[0],
        _ when name[0] == 'f' && int.TryParse(name.AsSpan(1), out var n) && n is >= 1 and <= 24 => (ushort)(0x70 + n - 1),
        _ => 0,
    };
}
