using Avalonia.Controls;
using Avalonia.Interactivity;

namespace CatToolBox.Mac.Views;

/// <summary>The About page: version, contributors and the open-source packages this build uses.</summary>
public partial class AboutView : UserControl
{
    /// <summary>Initializes a new instance of the AboutView class.</summary>
    public AboutView() => InitializeComponent();

    // Only the fixed https links of this page are opened, in the default browser.
    private void OnOpenLink(object? sender, RoutedEventArgs e)
    {
        if (sender is not Control control || control.Tag is not string url)
            return;
        if (!Uri.TryCreate(url, UriKind.Absolute, out var uri) || uri.Scheme != Uri.UriSchemeHttps)
            return;
        _ = TopLevel.GetTopLevel(this)?.Launcher.LaunchUriAsync(uri);
    }
}
