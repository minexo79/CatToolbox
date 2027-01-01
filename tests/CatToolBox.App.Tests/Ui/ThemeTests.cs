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
    public void Unknown_accent_falls_back_to_blue(string? key) => Assert.Equal("blue", AccentPalette.Find(key).Key);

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
    public void Terminal_stays_dark_in_both_themes()
    {
        Color Terminal(UiTheme theme) => ((SolidColorBrush)ThemeManager.BuildPalette(theme, "blue")["Ui.Brush.Terminal"]).Color;
        Assert.Equal(Terminal(UiTheme.Dark), Terminal(UiTheme.Light));
    }

    private static Color Brush(UiTheme theme, string accent, string key) =>
        ((SolidColorBrush)ThemeManager.BuildPalette(theme, accent)["Ui.Brush." + key]).Color;

    [Theory]
    [InlineData(UiTheme.Light)]
    [InlineData(UiTheme.Dark)]
    public void Sidebar_is_filled_with_the_accent_itself(UiTheme theme)
    {
        foreach (var accent in AccentPalette.All)
        {
            var nav = Brush(theme, accent.Key, "Nav");
            Assert.Equal((Color)ColorConverter.ConvertFromString(accent.Hex), nav);
            Assert.True(ColorContrast.Ratio(Brush(theme, accent.Key, "NavText"), nav) >= 2.0, $"{accent.Key} icons");
            Assert.True(ColorContrast.Ratio(Brush(theme, accent.Key, "NavSelected"), nav) >= 1.2, $"{accent.Key} selected");
            Assert.NotEqual(nav, Brush(theme, accent.Key, "NavHover"));
        }
    }

    [Theory]
    [InlineData("blue", true)]
    [InlineData("yellow-green", true)]
    [InlineData("orange", true)]
    [InlineData("red", true)]
    [InlineData("yellow", false)]
    [InlineData("white", false)]
    public void Sidebar_icons_are_white_unless_the_accent_is_pale(string accent, bool white) =>
        Assert.Equal(white, Brush(UiTheme.Light, accent, "NavText") == System.Windows.Media.Colors.White);
}
