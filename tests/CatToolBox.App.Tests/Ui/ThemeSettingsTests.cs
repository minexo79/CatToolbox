using CatToolBox.App.Services;
using CatToolBox.App.Tests.Terminals;
using CatToolBox.App.ViewModels;
using CatToolBox.Core.Abstractions;
using CatToolBox.UI.Theming;

namespace CatToolBox.App.Tests.Ui;

public sealed class ThemeSettingsTests
{
    [Fact]
    public void Core_and_ui_accent_keys_match() => Assert.Equal(AccentPalette.All.Select(a => a.Key), AccentColors.Keys);

    [Theory]
    [InlineData(null)]
    [InlineData("nope")]
    public void Bad_accent_normalizes_to_red(string? value) =>
        Assert.Equal("red", new AppSettings { AccentColor = value! }.Normalize().AccentColor);

    [Fact]
    public void Bad_theme_normalizes_to_light() =>
        Assert.Equal(AppTheme.Light, new AppSettings { Theme = (AppTheme)9 }.Normalize().Theme);

    [Fact]
    public void A_fresh_install_is_light_and_red()
    {
        var settings = new AppSettings();
        Assert.Equal(AppTheme.Light, settings.Theme);
        Assert.Equal("red", settings.AccentColor);
    }

    [Fact]
    public void Resolve_follows_the_system_only_when_asked()
    {
        Assert.Equal(UiTheme.Dark, ThemeService.Resolve(AppTheme.System, UiTheme.Dark));
        Assert.Equal(UiTheme.Light, ThemeService.Resolve(AppTheme.Light, UiTheme.Dark));
        Assert.Equal(UiTheme.Dark, ThemeService.Resolve(AppTheme.Dark, UiTheme.Light));
    }

    [Fact]
    public void Choosing_theme_and_accent_is_saved_and_the_swatch_marked()
    {
        var settings = new FakeSettings();
        var sut = new SettingsViewModel(settings);
        sut.Load();

        sut.Theme = AppTheme.Dark;
        sut.SelectAccentCommand.Execute("green");

        Assert.Equal(AppTheme.Dark, settings.Current.Theme);
        Assert.Equal("green", settings.Current.AccentColor);
        Assert.Equal("green", Assert.Single(sut.Accents, a => a.IsSelected).Key);
        Assert.Equal(24, sut.Accents.Count);
    }

    [Fact]
    public void Toggling_leaves_the_other_settings_alone_even_before_the_page_was_loaded()
    {
        var settings = new FakeSettings();
        settings.Update(settings.Current with { ToastSeconds = 20 });
        var sut = new SettingsViewModel(settings);

        sut.ToggleThemeCommand.Execute(null);   // tests have no app, so the shown theme is the default light one

        Assert.Equal(AppTheme.Dark, settings.Current.Theme);
        Assert.Equal(20, settings.Current.ToastSeconds);
    }
}
