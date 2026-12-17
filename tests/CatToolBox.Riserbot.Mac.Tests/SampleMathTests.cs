using System.Runtime.Versioning;
using CatToolBox.Riserbot.Mac;

namespace CatToolBox.Riserbot.Mac.Tests;

[SupportedOSPlatform("macos")]
public class SampleMathTests
{
    [Fact]
    public void CpuPercentIsBusyOverTotal()
    {
        var prev = new Mach.CpuLoadInfo { User = 10, System = 10, Idle = 80, Nice = 0 };
        var cur = new Mach.CpuLoadInfo { User = 20, System = 20, Idle = 140, Nice = 0 }; // +20 busy, +60 idle
        Assert.Equal(25, SampleMath.CpuPercent(prev, cur));
    }

    [Fact]
    public void CpuPercentIsZeroWithoutProgress() =>
        Assert.Equal(0, SampleMath.CpuPercent(new Mach.CpuLoadInfo(), new Mach.CpuLoadInfo()));

    [Fact]
    public void CpuPercentSurvivesCounterWrap()
    {
        var prev = new Mach.CpuLoadInfo { User = uint.MaxValue - 9, Idle = 0 };
        var cur = new Mach.CpuLoadInfo { User = 9, Idle = 100 }; // user wrapped 2^32-10 -> 9 = +19 ticks? no: +19 is user 0xFFFFFFF6->9
        Assert.Equal(19.0 / (19 + 100) * 100, SampleMath.CpuPercent(prev, cur), 6);
    }

    [Fact]
    public void UsedPagesMatchesActivityMonitorFormula()
    {
        var vm = new Mach.VmStatistics64 { InternalPageCount = 100, PurgeableCount = 10, WireCount = 5, CompressorPageCount = 7 };
        Assert.Equal(102UL, SampleMath.UsedPages(vm)); // (100 - 10) + 5 + 7
    }

    [Fact]
    public void UsedPagesNeverGoNegative()
    {
        var vm = new Mach.VmStatistics64 { InternalPageCount = 0, PurgeableCount = 50, WireCount = 1, CompressorPageCount = 0 };
        Assert.Equal(1UL, SampleMath.UsedPages(vm));
    }

    [Fact]
    public void PagesToGbConverts() => Assert.Equal(1, SampleMath.PagesToGB(65536, 16384));

    [Fact]
    public void RateMBsConvertsAndRejectsBadInput()
    {
        Assert.Equal(2, SampleMath.RateMBs(1048576 * 4, 2));      // 4 MB in 2 s
        Assert.Equal(0, SampleMath.RateMBs(100, 0));              // no elapsed time
        Assert.Equal(0, SampleMath.RateMBs(-5, 1));               // counter reset
    }

    [Theory]
    [InlineData(0.5f, 50)]
    [InlineData(0f, 0)]
    [InlineData(1f, 100)]
    [InlineData(1.4f, 100)]
    [InlineData(-0.2f, 0)]
    public void ScalarToPercentClampsAndRounds(float scalar, int percent) =>
        Assert.Equal(percent, SampleMath.ScalarToPercent(scalar));

    [Theory]
    [InlineData(50, 0.5f)]
    [InlineData(0, 0f)]
    [InlineData(150, 1f)]
    [InlineData(-3, 0f)]
    public void PercentToScalarClamps(int percent, float scalar) =>
        Assert.Equal(scalar, SampleMath.PercentToScalar(percent));
}
