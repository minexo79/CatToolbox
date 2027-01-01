using System.Windows;
using FontAwesome.Sharp;

namespace CatToolBox.UI.Windows;

/// <summary>The window behind <see cref="UiMessageBox"/>.</summary>
public partial class MessageWindow : UiWindow
{
    public MessageWindow(string title, string message, string yesText, string noText, UiMessageKind kind, bool defaultYes)
    {
        InitializeComponent();
        Title = title;
        Message.Text = message;
        YesButton.Content = yesText;
        NoButton.Content = noText;
        YesButton.IsDefault = defaultYes;
        NoButton.IsDefault = !defaultYes;
        KindIcon.Icon = kind == UiMessageKind.Warning ? IconChar.TriangleExclamation : IconChar.CircleQuestion;
        KindIcon.SetResourceReference(ForegroundProperty, kind == UiMessageKind.Warning ? "Ui.Brush.Warning" : "Ui.Brush.Accent");
        // The default button is the one that stands out; a No default keeps a risky Yes plain.
        var standsOut = defaultYes ? YesButton : NoButton;
        standsOut.SetResourceReference(StyleProperty, "Ui.Button.Primary");
        Loaded += (_, _) => standsOut.Focus();
    }

    private void OnYes(object sender, RoutedEventArgs e) => DialogResult = true;
}
