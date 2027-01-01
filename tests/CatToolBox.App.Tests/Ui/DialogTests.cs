using CatToolBox.UI.Windows;

namespace CatToolBox.App.Tests.Ui;

public sealed class DialogTests
{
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
