using System.Windows;
using System.Windows.Controls;

namespace CatToolBox.App.Views;

public partial class HomeView : UserControl
{
    public HomeView() => InitializeComponent();

    // Four cards in a row need room; in a narrow window they wrap to two by two.
    private void OnSizeChanged(object sender, SizeChangedEventArgs e) =>
        Stats.Columns = Entries.Columns = e.NewSize.Width < 760 ? 2 : 4;
}
