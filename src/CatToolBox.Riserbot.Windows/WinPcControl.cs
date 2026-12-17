using System.Diagnostics;
using System.Runtime.InteropServices;
using NAudio.CoreAudioApi;

namespace CatToolBox.Riserbot.Windows;

/// <summary>
/// Volume and microphone through Core Audio (default devices; a value above 0 also unmutes), brightness through DDC/CI (main monitor;
/// laptop panels have none and read 0), keys through SendInput, power through shutdown.exe / LockWorkStation / SetSuspendState.
/// DDC/CI is slow, so the brightness is read at start, after our own change and every 30 s.
/// </summary>
public sealed class WinPcControl : IPcControl, IDisposable
{
    private readonly MMDeviceEnumerator _devices = new();
    private int _brightness;
    private long _brightnessAt = long.MinValue;

    public Levels Levels()
    {
        if (Environment.TickCount64 - _brightnessAt > 30_000)
            _brightness = Brightness(null) ?? 0;
        var (vol, muted) = Read(DataFlow.Render);
        var (mic, micMuted) = Read(DataFlow.Capture);
        return new Levels(vol, _brightness, muted, mic, micMuted);
    }

    public void SetVolume(int percent) => Write(DataFlow.Render, percent);
    public void SetMic(int percent) => Write(DataFlow.Capture, percent);

    public void SetMicMuted(bool muted)
    {
        using var d = Default(DataFlow.Capture);
        if (d is not null)
            d.AudioEndpointVolume.Mute = muted;
    }

    public void SetBrightness(int percent)
    {
        _brightness = Brightness(Math.Clamp(percent, 0, 100)) ?? _brightness;
        _brightnessAt = Environment.TickCount64;
    }

    public void SendKeys(IReadOnlyList<string> keys)
    {
        var codes = keys.Select(Native.VirtualKey).ToArray();
        if (codes.Any(c => c == 0))
            return;
        var inputs = codes.Select(c => Native.Key(c, up: false)).Concat(codes.Reverse().Select(c => Native.Key(c, up: true))).ToArray();
        Native.SendInput((uint)inputs.Length, inputs, Marshal.SizeOf<Native.INPUT>());
    }

    public void Power(PowerAction action)
    {
        switch (action)
        {
            case PowerAction.Lock: Native.LockWorkStation(); break;
            case PowerAction.Sleep: Native.SetSuspendState(false, false, false); break;
            default:
                var arg = action switch { PowerAction.Shutdown => "/s /t 0", PowerAction.Reboot => "/r /t 0", _ => "/l" };
                Process.Start(new ProcessStartInfo("shutdown.exe", arg) { CreateNoWindow = true, UseShellExecute = false })?.Dispose();
                break;
        }
    }

    public void Dispose() => _devices.Dispose();

    private MMDevice? Default(DataFlow flow)
    {
        try { return _devices.HasDefaultAudioEndpoint(flow, Role.Multimedia) ? _devices.GetDefaultAudioEndpoint(flow, Role.Multimedia) : null; }
        catch (COMException) { return null; }
    }

    private (int Percent, bool Muted) Read(DataFlow flow)
    {
        using var d = Default(flow);
        return d is null ? (0, false) : ((int)Math.Round(d.AudioEndpointVolume.MasterVolumeLevelScalar * 100), d.AudioEndpointVolume.Mute);
    }

    private void Write(DataFlow flow, int percent)
    {
        using var d = Default(flow);
        if (d is null)
            return;
        d.AudioEndpointVolume.MasterVolumeLevelScalar = Math.Clamp(percent, 0, 100) / 100f;
        if (percent > 0)
            d.AudioEndpointVolume.Mute = false;
    }

    /// <summary>Reads (set = null) or sets the main monitor's brightness in percent; null when DDC/CI is not available.</summary>
    private static int? Brightness(int? set)
    {
        var monitor = Native.MonitorFromPoint(default, 1);
        if (!Native.GetNumberOfPhysicalMonitorsFromHMONITOR(monitor, out var count) || count == 0)
            return null;
        var list = new Native.PHYSICAL_MONITOR[count];
        if (!Native.GetPhysicalMonitorsFromHMONITOR(monitor, count, list))
            return null;
        try
        {
            var h = list[0].hPhysicalMonitor;
            if (!Native.GetMonitorBrightness(h, out var min, out var cur, out var max) || max <= min)
                return null;
            if (set is null)
                return (int)((cur - min) * 100 / (max - min));
            var value = (uint)(min + (max - min) * set.Value / 100);
            return Native.SetMonitorBrightness(h, value) ? set : null;
        }
        finally { Native.DestroyPhysicalMonitors(count, list); }
    }
}
