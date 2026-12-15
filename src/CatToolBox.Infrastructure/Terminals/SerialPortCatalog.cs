using System.IO.Ports;
using System.Text.RegularExpressions;
using CatToolBox.Core.Terminals;

namespace CatToolBox.Infrastructure.Terminals;

/// <summary>Lists the COM ports of this machine, COM2 before COM10.</summary>
public sealed partial class SerialPortCatalog : ISerialPortCatalog
{
    public IReadOnlyList<string> ListPorts()
    {
        try { return NaturalSort(SerialPort.GetPortNames()).ToList(); }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or InvalidOperationException) { return []; }
    }

    internal static IEnumerable<string> NaturalSort(IEnumerable<string> names) =>
        names.OrderBy(n => TextPart(n), StringComparer.OrdinalIgnoreCase).ThenBy(NumberPart).ThenBy(n => n, StringComparer.OrdinalIgnoreCase);

    private static string TextPart(string name) => DigitsAtEnd().Replace(name, "");

    private static int NumberPart(string name) => DigitsAtEnd().Match(name) is { Success: true } m && int.TryParse(m.Value, out var n) ? n : -1;

    [GeneratedRegex(@"\d+$")]
    private static partial Regex DigitsAtEnd();
}
