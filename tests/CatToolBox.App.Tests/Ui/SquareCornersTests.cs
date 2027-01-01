using System.Globalization;
using System.IO;
using System.Xml.Linq;

namespace CatToolBox.App.Tests.Ui;

public sealed class SquareCornersTests
{
    // Round shapes (a radio button, a colour dot) and the on/off switch stay round; nothing else has rounded corners.
    [Fact]
    public void Nothing_in_the_xaml_has_rounded_corners()
    {
        var rounded = new[] { "CatToolBox.App", "CatToolBox.UI" }
            .SelectMany(p => Directory.EnumerateFiles(Path.Combine(Repo.Root, "src", p), "*.xaml", SearchOption.AllDirectories))
            .Where(f => !f.Contains($"{Path.DirectorySeparatorChar}obj{Path.DirectorySeparatorChar}"))
            .SelectMany(f => XDocument.Load(f).Descendants()
                .Where(e => !IsCircle(e) && !IsSwitchTrack(e) && Radius(e) is { } radius && radius.Split(',').Any(part => part.Trim() != "0"))
                .Select(e => $"{Path.GetFileName(f)}: {e.Name.LocalName} {Radius(e)}"));
        Assert.Empty(rounded);
    }

    private static bool IsSwitchTrack(XElement e) => e.Attributes().Any(a => a.Name.LocalName == "Name" && a.Value == "Track");

    private static string? Radius(XElement e) =>
        (string?)e.Attribute("CornerRadius") ?? (string?)e.Attribute("RadiusX")
        ?? ((string?)e.Attribute("Property") == "CornerRadius" ? (string?)e.Attribute("Value") : null);

    private static bool IsCircle(XElement e) =>
        (string?)e.Attribute("Width") is { } width && width == (string?)e.Attribute("Height")
        && double.TryParse(Radius(e), CultureInfo.InvariantCulture, out var radius)
        && radius * 2 == double.Parse(width, CultureInfo.InvariantCulture);
}
