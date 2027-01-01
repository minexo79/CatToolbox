using System.Windows.Media;
using CatToolBox.UI.Theming;

namespace CatToolBox.App.Tests.Ui;

public sealed class ThemeTests
{
    [Fact]
    public void Palette_has_24_unique_keys() => Assert.Equal(24, AccentPalette.All.Select(a => a.Key).Distinct().Count());

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("nope")]
    public void Unknown_accent_falls_back_to_the_icon_red(string? key) => Assert.Equal("red", AccentPalette.Find(key).Key);

    [Fact]
    public void Every_accent_is_readable_in_both_themes()
    {
        foreach (var theme in new[] { UiTheme.Light, UiTheme.Dark })
        foreach (var accent in AccentPalette.All)
        {
            var palette = ThemeManager.BuildPalette(theme, accent.Key);
            Color C(string key) => ((SolidColorBrush)palette["Ui.Brush." + key]).Color;
            Assert.True(ColorContrast.Ratio(C("Accent"), C("Background")) >= 3.0, $"{theme} {accent.Key}");
            Assert.True(ColorContrast.Ratio(C("Accent"), C("Surface")) >= 3.0, $"{theme} {accent.Key} surface");
            Assert.True(ColorContrast.Ratio(C("OnAccent"), C("Accent")) >= 4.5, $"{theme} {accent.Key} text");
        }
    }

    [Fact]
    public void The_red_swatch_is_the_red_of_the_app_icon() => Assert.Equal("#E03832", AccentPalette.Find("red").Hex);

    [Fact]
    public void Terminal_stays_dark_in_both_themes()
    {
        Color Terminal(UiTheme theme) => ((SolidColorBrush)ThemeManager.BuildPalette(theme, "blue")["Ui.Brush.Terminal"]).Color;
        Assert.Equal(Terminal(UiTheme.Dark), Terminal(UiTheme.Light));
    }
}
