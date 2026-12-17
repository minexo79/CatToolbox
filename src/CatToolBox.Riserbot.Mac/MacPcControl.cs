using System.Runtime.Versioning;
using Microsoft.Extensions.Logging;
using static CatToolBox.Riserbot.Mac.CoreAudio;

namespace CatToolBox.Riserbot.Mac;

/// <summary>
/// Volume, mute and microphone through Core Audio on the default output/input device: the main-element
/// VolumeScalar, falling back to the average of channels 1 and 2; Mute the same way. Setting a level above 0
/// also unmutes, like Windows. Nothing here triggers a permission prompt.
///
/// Brightness has no public API on current macOS: Levels().Brightness is always 0 and SetBrightness does
/// nothing.
///
/// SendKeys and Power are REFUSED by design: the RiserBot link is unauthenticated ws:// and key injection
/// would also need Accessibility permission. Each call logs one Warning without the key names and does
/// nothing.
/// </summary>
[SupportedOSPlatform("macos")]
public sealed class MacPcControl : IPcControl
{
    private readonly ILogger<MacPcControl> _log;

    public MacPcControl(ILogger<MacPcControl> log) => _log = log;

    public Levels Levels()
    {
        var (vol, muted) = Read(DefaultOutputDevice, ScopeOutput);
        var (mic, micMuted) = Read(DefaultInputDevice, ScopeInput);
        return new Levels(vol, 0, muted, mic, micMuted);
    }

    public void SetVolume(int percent) => WriteLevel(DefaultOutputDevice, ScopeOutput, percent);
    public void SetMic(int percent) => WriteLevel(DefaultInputDevice, ScopeInput, percent);
    public void SetMicMuted(bool muted) => WriteMute(DefaultInputDevice, ScopeInput, muted);
    public void SetBrightness(int percent) { } // no public API; see class comment
    public void SendKeys(IReadOnlyList<string> keys) => _log.LogWarning("Remote keys are disabled on macOS");
    public void Power(PowerAction action) => _log.LogWarning("Remote power commands are disabled on macOS");

    /// <summary>The current default device for a selector; 0 (unknown object) when none exists.</summary>
    private static uint Device(uint selector)
    {
        var address = new PropertyAddress { Selector = selector, Scope = ScopeGlobal, Element = ElementMain };
        uint size = sizeof(uint);
        return GetU32(SystemObject, ref address, 0, IntPtr.Zero, ref size, out var id) == 0 ? id : 0;
    }

    private static (int Percent, bool Muted) Read(uint selector, uint scope)
    {
        var device = Device(selector);
        if (device == 0)
            return (0, false);
        return (Level(device, scope) is { } s ? SampleMath.ScalarToPercent(s) : 0, Muted(device, scope));
    }

    /// <summary>The main-element volume scalar, else the average over the channels that expose one (1 and 2).</summary>
    private static float? Level(uint device, uint scope)
    {
        var main = new PropertyAddress { Selector = VolumeScalar, Scope = scope, Element = ElementMain };
        uint size = sizeof(float);
        if (AudioObjectHasProperty(device, ref main) && GetF32(device, ref main, 0, IntPtr.Zero, ref size, out var f) == 0)
            return f;
        float sum = 0;
        var n = 0;
        for (uint element = 1; element <= 2; element++)
        {
            var address = new PropertyAddress { Selector = VolumeScalar, Scope = scope, Element = element };
            size = sizeof(float);
            if (AudioObjectHasProperty(device, ref address) && GetF32(device, ref address, 0, IntPtr.Zero, ref size, out f) == 0)
            {
                sum += f;
                n++;
            }
        }
        return n > 0 ? sum / n : null;
    }

    private static bool Muted(uint device, uint scope)
    {
        for (uint element = 0; element <= 2; element++)
        {
            var address = new PropertyAddress { Selector = Mute, Scope = scope, Element = element };
            uint size = sizeof(uint);
            if (AudioObjectHasProperty(device, ref address) && GetU32(device, ref address, 0, IntPtr.Zero, ref size, out var m) == 0)
                return m != 0;
        }
        return false;
    }

    /// <summary>Writes the scalar to the main element or, when it has none, to every channel that has one; percent > 0 unmutes.</summary>
    private static void WriteLevel(uint selector, uint scope, int percent)
    {
        var device = Device(selector);
        if (device == 0)
            return;
        var scalar = SampleMath.PercentToScalar(percent);
        var main = new PropertyAddress { Selector = VolumeScalar, Scope = scope, Element = ElementMain };
        if (AudioObjectHasProperty(device, ref main))
        {
            SetF32(device, ref main, 0, IntPtr.Zero, sizeof(float), ref scalar);
        }
        else
        {
            for (uint element = 1; element <= 8; element++)
            {
                var address = new PropertyAddress { Selector = VolumeScalar, Scope = scope, Element = element };
                if (AudioObjectHasProperty(device, ref address))
                    SetF32(device, ref address, 0, IntPtr.Zero, sizeof(float), ref scalar);
            }
        }
        if (percent > 0)
            WriteMuteOnDevice(device, scope, false);
    }

    private static void WriteMute(uint selector, uint scope, bool muted)
    {
        var device = Device(selector);
        if (device != 0)
            WriteMuteOnDevice(device, scope, muted);
    }

    private static void WriteMuteOnDevice(uint device, uint scope, bool muted)
    {
        uint value = muted ? 1u : 0u;
        var main = new PropertyAddress { Selector = Mute, Scope = scope, Element = ElementMain };
        if (AudioObjectHasProperty(device, ref main))
        {
            SetU32(device, ref main, 0, IntPtr.Zero, sizeof(uint), ref value);
            return;
        }
        for (uint element = 1; element <= 2; element++)
        {
            var address = new PropertyAddress { Selector = Mute, Scope = scope, Element = element };
            if (AudioObjectHasProperty(device, ref address))
                SetU32(device, ref address, 0, IntPtr.Zero, sizeof(uint), ref value);
        }
    }
}
