using System.Windows.Controls;
using System.Windows.Input;
using CatToolBox.App.ViewModels.Apify;

namespace CatToolBox.App.Views.Apify;

public partial class MatchesView : UserControl
{
    public MatchesView() => InitializeComponent();

    private void OnRowDoubleClick(object sender, MouseButtonEventArgs e)
    {
        if (sender is DataGridRow { Item: MatchRow row } && DataContext is MatchesViewModel viewModel)
            viewModel.OpenCommand.Execute(row);
    }
}
