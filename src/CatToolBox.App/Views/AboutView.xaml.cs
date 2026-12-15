using System.Diagnostics;
using System.Windows.Controls;
using System.Windows.Navigation;

namespace CatToolBox.App.Views;

public partial class AboutView : UserControl
{
    public AboutView() => InitializeComponent();

    // Only the fixed https links of this page are opened, in the default browser.
    private void OnNavigate(object sender, RequestNavigateEventArgs e)
    {
        if (e.Uri.Scheme == Uri.UriSchemeHttps)
            Process.Start(new ProcessStartInfo(e.Uri.AbsoluteUri) { UseShellExecute = true });
        e.Handled = true;
    }
}
