using System.Globalization;
using System.IO;
using System.Xml.Linq;

namespace CatToolBox.App.Tests.Ui;

public sealed class NarrowButtonTests
{
    // The button style pads 12 px on each side, which leaves no room for the icon in a button this narrow.
    [Fact]
    public void Narrow_buttons_set_their_own_padding()
    {
        var clipped = Directory.EnumerateFiles(Repo.App, "*.xaml", SearchOption.AllDirectories)
            .Where(f => !f.Contains($"{Path.DirectorySeparatorChar}obj{Path.DirectorySeparatorChar}"))
            .SelectMany(f => XDocument.Load(f).Descendants()
                .Where(e => e.Name.LocalName is "Button" or "ToggleButton"
                    && double.TryParse((string?)e.Attribute("Width"), CultureInfo.InvariantCulture, out var width) && width <= 40
                    && e.Attribute("Padding") is null && e.Attribute("Style") is null)
                .Select(e => $"{Path.GetFileName(f)} Width={(string?)e.Attribute("Width")}"));
        Assert.Empty(clipped);
    }
}
