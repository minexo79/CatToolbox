using System.Runtime.Versioning;
using CatToolBox.Riserbot;
using CatToolBox.Riserbot.Mac;
using Microsoft.Extensions.Logging.Abstractions;

namespace CatToolBox.Riserbot.Mac.Tests;

[SupportedOSPlatform("macos")]
public class PcControlTests
{
    private readonly MacPcControl _control = new(NullLogger<MacPcControl>.Instance);

    [Fact]
    public void SendKeysIsRefusedWithoutThrowing()
    {
        var ex = Record.Exception(() => _control.SendKeys(["ctrl", "c"]));
        Assert.Null(ex);
    }

    [Fact]
    public void EveryPowerActionIsRefusedWithoutThrowing()
    {
        foreach (var action in Enum.GetValues<PowerAction>())
            Assert.Null(Record.Exception(() => _control.Power(action)));
    }

    [Fact]
    public void SetBrightnessIsANoOp() => Assert.Null(Record.Exception(() => _control.SetBrightness(50)));
}
