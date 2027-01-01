using System.Windows;
using System.Windows.Controls;
using System.Windows.Threading;
using CatToolBox.UI;
using CatToolBox.UI.Windows;

namespace CatToolBox.App.Tests.Ui;

public sealed class LayoutTests
{
    private static ResourceDictionary Styles() =>
        (ResourceDictionary)Application.LoadComponent(new Uri("/CatToolBox.UI;component/Themes/Controls.xaml", UriKind.Relative));

    private static void Pump() => Dispatcher.CurrentDispatcher.Invoke(() => { }, DispatcherPriority.ApplicationIdle);

    // Typed text starts where the watermark does: border 1 + padding 6 + the caret margin of 2.
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void Typed_text_lines_up_with_the_watermark(bool multiline) => Sta.Run(() =>
    {
        var window = new Window { Width = 300, Height = 200, Left = -10000, ShowInTaskbar = false, ShowActivated = false };
        window.Resources.MergedDictionaries.Add(Styles());
        var box = new TextBox { Text = "abc", AcceptsReturn = multiline };
        Watermark.SetText(box, "hint");
        window.Content = box;
        window.Show();
        Pump();

        Assert.InRange(box.GetRectFromCharacterIndex(0).X, 8, 10);
        window.Close();
    });

    // A window sized to its content must not keep the system frame's size as an empty band beside and below it.
    [Fact]
    public void A_dialog_is_exactly_as_big_as_its_content() => Sta.Run(() =>
    {
        var content = new Border { Width = 300, Height = 120 };
        var window = new UiWindow { SizeToContent = SizeToContent.WidthAndHeight, Left = -10000, ShowInTaskbar = false, ShowActivated = false, Content = content };
        window.Resources.MergedDictionaries.Add(Styles());
        window.Style = (Style)window.Resources.MergedDictionaries[0][typeof(UiWindow)];
        window.Show();
        Pump();

        Assert.Equal(302, window.ActualWidth, 1.0);                              // content + border
        Assert.Equal(120 + UiWindow.CaptionHeight + 2, window.ActualHeight, 1.0);
        window.Close();
    });
}
