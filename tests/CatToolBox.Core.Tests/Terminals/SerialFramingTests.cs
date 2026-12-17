using CatToolBox.Core.Terminals;

namespace CatToolBox.Core.Tests.Terminals;

public sealed class SerialFramingTests
{
    [Theory]
    [InlineData(SerialParity.None, true)]
    [InlineData(SerialParity.Odd, true)]
    [InlineData(SerialParity.Even, true)]
    [InlineData(SerialParity.Mark, false)]
    [InlineData(SerialParity.Space, false)]
    public void Outside_Windows_only_none_odd_and_even_parity_are_applied(SerialParity parity, bool supported)
    {
        Assert.Equal(supported, SerialFraming.IsSupported(parity, windows: false));
        Assert.True(SerialFraming.IsSupported(parity, windows: true));
    }

    [Theory]
    [InlineData(SerialStopBits.One, true)]
    [InlineData(SerialStopBits.OnePointFive, false)]
    [InlineData(SerialStopBits.Two, true)]
    public void Outside_Windows_one_and_a_half_stop_bits_are_not_applied(SerialStopBits stopBits, bool supported)
    {
        Assert.Equal(supported, SerialFraming.IsSupported(stopBits, windows: false));
        Assert.True(SerialFraming.IsSupported(stopBits, windows: true));
    }
}
