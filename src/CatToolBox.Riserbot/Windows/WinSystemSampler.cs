using System.Runtime.InteropServices;
using LibreHardwareMonitor.Hardware;
using Microsoft.Win32;

namespace CatToolBox.Riserbot.Windows;

/// <summary>
/// PC state through LibreHardwareMonitorLib: CPU and GPU load, RAM, network speed and (when the driver can load, normally only
/// as administrator, with the PawnIO driver installed) temperatures; the CPU clock comes from <see cref="WinCpuClock"/>; disks come from <see cref="DriveInfo"/>. Anything unreadable is 0 (temperatures: null).
/// </summary>
public sealed class WinSystemSampler : ISystemSampler, IDisposable
{
    private const double MB = 1048576, GB = 1073741824;
    private readonly Computer _pc = new() { IsCpuEnabled = true, IsGpuEnabled = true, IsMemoryEnabled = true, IsNetworkEnabled = true };
    private bool _opened, _open;
    private bool _first = true;
    private readonly WinCpuClock _clock = new();

    /// <summary>Opens the hardware monitor on first use, so a PC that never connects never loads its driver.</summary>
    private bool Open()
    {
        if (!_opened)
        {
            _opened = true;
            try { _pc.Open(); _open = true; }
            catch (Exception ex) when (ex is not OutOfMemoryException) { /* every value stays 0 */ }
        }
        return _open;
    }

    public PcSample Sample()
    {
        double cpu = 0, gpu = 0, used = 0, avail = 0, down = 0, up = 0;
        double? cpuTemp = null, gpuTemp = null;
        if (Open())
            foreach (var hw in All())
            {
                hw.Update();
                foreach (var s in hw.Sensors)
                {
                    if (s.Value is not { } v || float.IsNaN(v))
                        continue;
                    switch (hw.HardwareType, s.SensorType, s.Name)
                    {
                        case (HardwareType.Cpu, SensorType.Load, "CPU Total"): cpu = v; break;
                        case (HardwareType.Cpu, SensorType.Temperature, _): cpuTemp = Math.Max(cpuTemp ?? 0, v); break;
                        case (HardwareType.GpuNvidia or HardwareType.GpuAmd or HardwareType.GpuIntel, SensorType.Load, "GPU Core" or "D3D 3D"): gpu = Math.Max(gpu, v); break;
                        case (HardwareType.GpuNvidia or HardwareType.GpuAmd or HardwareType.GpuIntel, SensorType.Temperature, "GPU Core"): gpuTemp = Math.Max(gpuTemp ?? 0, v); break;
                        case (HardwareType.Memory, SensorType.Data, "Memory Used"): used = v; break;
                        case (HardwareType.Memory, SensorType.Data, "Memory Available"): avail = v; break;
                        case (HardwareType.Network, SensorType.Throughput, "Download Speed"): down += v; break;
                        case (HardwareType.Network, SensorType.Throughput, "Upload Speed"): up += v; break;
                    }
                }
            }
        long diskTotal = 0, diskFree = 0;
        foreach (var d in DriveInfo.GetDrives().Where(d => d.DriveType == DriveType.Fixed && d.IsReady))
        {
            diskTotal += d.TotalSize;
            diskFree += d.AvailableFreeSpace;
        }
        var first = _first;
        _first = false;   // the first sample has no earlier one to average with
        return new PcSample(first ? 0 : cpu, first ? 0 : gpu, used, used + avail, (diskTotal - diskFree) / GB, diskTotal / GB,
            first ? 0 : down / MB, first ? 0 : up / MB, Round(cpuTemp), Round(gpuTemp), _clock.Read());
    }

    public PcInfo Info()
    {
        string Name(params HardwareType[] types) => Open() ? All().FirstOrDefault(h => types.Contains(h.HardwareType))?.Name ?? "" : "";
        return new PcInfo(Environment.MachineName, Name(HardwareType.Cpu), Name(HardwareType.GpuNvidia, HardwareType.GpuAmd, HardwareType.GpuIntel), OsName());
    }

    public void Dispose()
    {
        _clock.Dispose();
        if (_open) _pc.Close();
    }

    private IEnumerable<IHardware> All() => _pc.Hardware.SelectMany(h => h.SubHardware.Prepend(h));

    private static int? Round(double? t) => t is > 0 and < 150 ? (int)Math.Round(t.Value) : null;

    private static string OsName()
    {
        try
        {
            using var key = Registry.LocalMachine.OpenSubKey(@"SOFTWARE\Microsoft\Windows NT\CurrentVersion");
            var name = key?.GetValue("ProductName") as string;
            var build = Environment.OSVersion.Version.Build;
            // The registry still says "Windows 10" on Windows 11 (build ≥ 22000).
            if (name is not null && build >= 22000)
                name = name.Replace("Windows 10", "Windows 11");
            var display = key?.GetValue("DisplayVersion") as string;
            return name is null ? RuntimeInformation.OSDescription : $"{name} {display}".Trim();
        }
        catch (Exception ex) when (ex is System.Security.SecurityException or UnauthorizedAccessException)
        {
            return RuntimeInformation.OSDescription;
        }
    }
}
