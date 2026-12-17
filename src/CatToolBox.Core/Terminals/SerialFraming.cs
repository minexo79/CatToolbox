namespace CatToolBox.Core.Terminals;

/// <summary>
/// Which line settings the serial driver really applies. On macOS and Linux .NET's serial port silently turns Mark/Space
/// parity into no parity and 1.5 stop bits into 2, which connects but garbles every frame; those are offered and
/// accepted on Windows only.
/// </summary>
public static class SerialFraming
{
    public static bool IsSupported(SerialParity parity) => IsSupported(parity, OperatingSystem.IsWindows());

    public static bool IsSupported(SerialStopBits stopBits) => IsSupported(stopBits, OperatingSystem.IsWindows());

    public static bool IsSupported(SerialParity parity, bool windows) =>
        windows || parity is not (SerialParity.Mark or SerialParity.Space);

    public static bool IsSupported(SerialStopBits stopBits, bool windows) =>
        windows || stopBits != SerialStopBits.OnePointFive;
}
