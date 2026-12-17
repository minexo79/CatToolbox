namespace CatToolBox.Riserbot.Mac;

/// <summary>Pure arithmetic behind the sampler and the audio levels; every function is unit-tested.</summary>
internal static class SampleMath
{
    private const double MB = 1048576, GB = 1073741824;

    /// <summary>Busy ticks (user + system + nice) as a percent of all ticks between two reads; deltas wrap mod 2^32.</summary>
    public static double CpuPercent(Mach.CpuLoadInfo prev, Mach.CpuLoadInfo cur)
    {
        var busy = (ulong)Delta(prev.User, cur.User) + Delta(prev.System, cur.System) + Delta(prev.Nice, cur.Nice);
        var total = busy + Delta(prev.Idle, cur.Idle);
        return total == 0 ? 0 : Math.Clamp(busy * 100.0 / total, 0, 100);
    }

    /// <summary>32-bit counter delta; counters wrap, so the subtraction is taken mod 2^32.</summary>
    public static uint Delta(uint prev, uint cur) => unchecked(cur - prev);

    /// <summary>
    /// Pages Activity Monitor counts as "Memory Used": anonymous minus purgeable (≈ App Memory) plus wired plus
    /// compressor pages. Clamp at zero — the kernel can report purgeable above internal transiently.
    /// </summary>
    public static ulong UsedPages(Mach.VmStatistics64 vm) =>
        (ulong)Math.Max(0L, (long)vm.InternalPageCount - vm.PurgeableCount) + vm.WireCount + vm.CompressorPageCount;

    public static double PagesToGB(ulong pages, ulong pageSize) => pages * (double)pageSize / GB;
    public static double BytesToGB(long bytes) => bytes > 0 ? bytes / GB : 0;
    public static double BytesToGB(ulong bytes) => bytes / GB;

    /// <summary>A byte-counter delta over elapsed seconds as MB/s; 0 when the counter reset or no time passed.</summary>
    public static double RateMBs(long bytes, double seconds) => bytes > 0 && seconds > 0 ? bytes / MB / seconds : 0;

    public static int ScalarToPercent(float scalar) => (int)Math.Round(Math.Clamp(scalar, 0, 1) * 100);
    public static float PercentToScalar(int percent) => Math.Clamp(percent, 0, 100) / 100f;
}
