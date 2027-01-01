using CatToolBox.UI.Windows;

namespace CatToolBox.App.Tests.Ui;

public sealed class DialogTests
{
    [Fact]
    public void Without_a_title_bar_only_a_thin_strip_drags_the_window() => Sta.Run(() =>
    {
        var window = new UiWindow();
        var chrome = System.Windows.Shell.WindowChrome.GetWindowChrome(window);
        Assert.Equal(32, chrome.CaptionHeight);

        window.ShowTitleBar = false;

        Assert.Equal(20, System.Windows.Shell.WindowChrome.GetWindowChrome(window).CaptionHeight);
        window.Close();
    });

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void Enter_picks_the_default_and_escape_means_no(bool defaultYes) => Sta.Run(() =>
    {
        var window = new MessageWindow("title", "message", "Yes", "No", UiMessageKind.Warning, defaultYes);

        Assert.Equal(defaultYes, window.YesButton.IsDefault);
        Assert.Equal(!defaultYes, window.NoButton.IsDefault);
        Assert.True(window.NoButton.IsCancel);
        Assert.False(window.YesButton.IsCancel);
        window.Close();
    });
}
