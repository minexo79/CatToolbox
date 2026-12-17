using System.Diagnostics;
using System.Net.NetworkInformation;
using System.Runtime.InteropServices;
using System.Runtime.Versioning;

namespace CatToolBox.Riserbot.Mac;

/// <summary>
/// PC state from public macOS APIs, all syscall-cheap so a 1 Hz poll is free. CPU load is the delta of
/// host_statistics(HOST_CPU_LOAD_INFO) ticks; RAM used is host_statistics64(HOST_VM_INFO64) pages times
/// host_page_size (see <see cref="SampleMath.UsedPages"/>); the disk is the DriveInfo volume holding the user's
/// home; network rates are NetworkInterface byte-counter deltas over the elapsed time, summed over non-loopback
/// interfaces; GPU load and model come from the IOKit accelerator's PerformanceStatistics. Temperatures and the
/// CPU clock have no public API on Apple Silicon (hw.cpufrequency is gone), so they stay null. Rates are
/// averages since the previous Sample(); the first call reports 0 for them. Any kernel call that fails leaves
/// its value at 0.
/// </summary>
[SupportedOSPlatform("macos")]
public sealed class MacSystemSampler : ISystemSampler
{
    private Mach.CpuLoadInfo _prevCpu;
    private bool _havePrevCpu;
    private long _prevRx, _prevTx, _prevNetAt;
    private string? _gpuModel;

    public PcSample Sample()
    {
        var (gpu, model) = Accelerator.Read();
        _gpuModel ??= model;
        var (ramUsed, ramTotal) = Ram();
        var (diskUsed, diskTotal) = Disk();
        var (down, up) = Network();
        return new PcSample(Cpu(), gpu, ramUsed, ramTotal, diskUsed, diskTotal, down, up);
    }

    public PcInfo Info()
    {
        var cpu = Mach.SysctlString("machdep.cpu.brand_string") ?? "Mac";
        var os = Mach.SysctlString("kern.osproductversion");
        return new PcInfo(ComputerName(), cpu, _gpuModel ?? Accelerator.Read().Model ?? cpu,
            os is not null ? $"macOS {os}" : RuntimeInformation.OSDescription);
    }

    /// <summary>Busy ticks since the previous call as a percent; 0 on the first call or when the read fails.</summary>
    private double Cpu()
    {
        uint count = 4;
        if (Mach.host_statistics(Mach.HostSelf(), Mach.HostCpuLoadInfo, out var cur, ref count) != 0)
            return 0;
        var pct = _havePrevCpu ? SampleMath.CpuPercent(_prevCpu, cur) : 0;
        _prevCpu = cur;
        _havePrevCpu = true;
        return pct;
    }

    private static (double Used, double Total) Ram()
    {
        var total = SampleMath.BytesToGB(Mach.SysctlU64("hw.memsize"));
        var host = Mach.HostSelf();
        uint count = (uint)(Marshal.SizeOf<Mach.VmStatistics64>() / sizeof(uint));
        if (Mach.host_page_size(host, out var pageSize) != 0 ||
            Mach.host_statistics64(host, Mach.HostVmInfo64, out var vm, ref count) != 0)
            return (0, total);
        return (SampleMath.PagesToGB(SampleMath.UsedPages(vm), pageSize), total);
    }

    /// <summary>The volume holding the user's home directory.</summary>
    private static (double Used, double Total) Disk()
    {
        try
        {
            var d = new DriveInfo(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile));
            return d.IsReady ? (SampleMath.BytesToGB(d.TotalSize - d.AvailableFreeSpace), SampleMath.BytesToGB(d.TotalSize)) : (0, 0);
        }
        catch (Exception ex) when (ex is ArgumentException or IOException or UnauthorizedAccessException)
        {
            return (0, 0);
        }
    }

    /// <summary>Received/sent byte-counter deltas since the previous call; 0 on the first call.</summary>
    private (double Down, double Up) Network()
    {
        long rx = 0, tx = 0;
        foreach (var ni in NetworkInterface.GetAllNetworkInterfaces())
        {
            if (ni.NetworkInterfaceType == NetworkInterfaceType.Loopback || ni.OperationalStatus != OperationalStatus.Up)
                continue;
            try
            {
                var st = ni.GetIPStatistics();
                rx += st.BytesReceived;
                tx += st.BytesSent;
            }
            catch (Exception ex) when (ex is NetworkInformationException or NotImplementedException or PlatformNotSupportedException)
            {
                // An interface with no statistics contributes nothing.
            }
        }
        var now = Stopwatch.GetTimestamp();
        var seconds = _prevNetAt == 0 ? 0 : Stopwatch.GetElapsedTime(_prevNetAt, now).TotalSeconds;
        var result = (SampleMath.RateMBs(rx - _prevRx, seconds), SampleMath.RateMBs(tx - _prevTx, seconds));
        (_prevRx, _prevTx, _prevNetAt) = (rx, tx, now);
        return result;
    }

    private static string ComputerName()
    {
        var cf = SysConfig.SCDynamicStoreCopyComputerName(IntPtr.Zero, IntPtr.Zero);
        try { return Cf.ToText(cf) ?? Environment.MachineName; }
        finally { if (cf != IntPtr.Zero) Cf.CFRelease(cf); }
    }
}

/// <summary>
/// The GPU's "Device Utilization %" and model from the IOKit accelerator service: IOGPU on Apple Silicon
/// (AGXAccelerator*), IOAccelerator on Intel Macs. Everything missing reads as 0 percent / null model.
/// </summary>
[SupportedOSPlatform("macos")]
internal static class Accelerator
{
    private static readonly string[] ClassNames = ["IOGPU", "IOAccelerator"];
    private static readonly string[] UtilizationKeys = ["Device Utilization %", "GPU Activity(%)", "Renderer Utilization %"];

    public static (double Utilization, string? Model) Read()
    {
        double util = 0;
        string? model = null;
        try
        {
            foreach (var cls in ClassNames)
            {
                if (Scan(cls, ref util, ref model))
                    break;
            }
        }
        catch (Exception ex) when (ex is DllNotFoundException or EntryPointNotFoundException or MarshalDirectiveException)
        {
            // No IOKit: utilization stays 0.
        }
        return (util, model);
    }

    /// <summary>True when at least one service of the class was found; folds its values into util/model.</summary>
    private static bool Scan(string cls, ref double util, ref string? model)
    {
        var name = Marshal.StringToCoTaskMemUTF8(cls);
        var matching = IoKit.IOServiceMatching(name);
        Marshal.FreeCoTaskMem(name);
        if (matching == IntPtr.Zero)
            return false;
        // IOServiceGetMatchingServices consumes one reference to the matching dictionary.
        if (IoKit.IOServiceGetMatchingServices(0, matching, out var iter) != 0 || iter == IntPtr.Zero)
            return false;
        var found = false;
        try
        {
            IntPtr entry;
            while ((entry = IoKit.IOIteratorNext(iter)) != IntPtr.Zero)
            {
                found = true;
                try
                {
                    var (u, m) = ReadEntry(entry);
                    util = Math.Max(util, u);
                    model ??= m;
                }
                finally { IoKit.IOObjectRelease(entry); }
            }
        }
        finally { IoKit.IOObjectRelease(iter); }
        return found;
    }

    private static (double, string?) ReadEntry(IntPtr entry)
    {
        if (IoKit.IORegistryEntryCreateCFProperties(entry, out var props, IntPtr.Zero, 0) != 0 || props == IntPtr.Zero)
            return (0, null);
        try
        {
            double util = 0;
            var perf = Cf.DictValue(props, "PerformanceStatistics");
            foreach (var key in UtilizationKeys)
                if (Cf.Number(Cf.DictValue(perf, key)) is { } v)
                    util = Math.Max(util, v);
            return (Math.Clamp(util, 0, 100), Cf.AnyText(Cf.DictValue(props, "model")));
        }
        finally { Cf.CFRelease(props); }
    }
}
