using System.Runtime.Versioning;
using CatToolBox.Riserbot.Mac;
using Microsoft.Extensions.Logging.Abstractions;

namespace CatToolBox.Riserbot.Mac.Tests;

/// <summary>Reads the REAL machine: Mach counters, audio devices, IOKit. Only value ranges are asserted.</summary>
[SupportedOSPlatform("macos")]
[Trait("Category", "RealHardware")]
public class MachineSmokeTests
{
    [Fact]
    public void TwoSamplesStayInRange()
    {
        var sampler = new MacSystemSampler();
        var first = sampler.Sample();
        Assert.Equal(0, first.Cpu);          // rates have no previous sample to average with
        Assert.Equal(0, first.Down);
        Assert.Equal(0, first.Up);
        Thread.Sleep(300);
        var s = sampler.Sample();
        Assert.InRange(s.Cpu, 0, 100);
        Assert.InRange(s.Gpu, 0, 100);
        Assert.True(s.RamTotalGB > 0);
        Assert.True(s.RamUsedGB > 0 && s.RamUsedGB <= s.RamTotalGB);
        Assert.True(s.DiskTotalGB > 0);
        Assert.True(s.DiskUsedGB >= 0 && s.DiskUsedGB <= s.DiskTotalGB);
        Assert.True(s.Down >= 0 && s.Up >= 0);
        Assert.Null(s.CpuTemp);              // no public API on Apple Silicon
        Assert.Null(s.GpuTemp);
        Assert.Null(s.CpuMHz);
    }

    [Fact]
    public void InfoIsFilled()
    {
        var info = new MacSystemSampler().Info();
        Assert.False(string.IsNullOrWhiteSpace(info.Name));
        Assert.False(string.IsNullOrWhiteSpace(info.Cpu));
        Assert.False(string.IsNullOrWhiteSpace(info.Gpu));
        Assert.StartsWith("macOS ", info.Os);
    }

    [Fact]
    public void LevelsStayInRange()
    {
        var levels = new MacPcControl(NullLogger<MacPcControl>.Instance).Levels();
        Assert.InRange(levels.Volume, 0, 100);
        Assert.InRange(levels.Mic, 0, 100);
        Assert.Equal(0, levels.Brightness);  // no public API on macOS
    }
}
