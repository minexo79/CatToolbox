using Avalonia.Controls;
using Avalonia.Input;
using CatToolBox.App.ViewModels.Apify;

namespace CatToolBox.Mac.Views.Apify;

/// <summary>The matched-posts page: check now, polling, and the list.</summary>
public partial class MatchesView : UserControl
{
    /// <summary>Initializes a new instance of the <see cref="MatchesView"/> class.</summary>
    public MatchesView() => InitializeComponent();

    private void OnRowDoubleTapped(object? sender, TappedEventArgs e)
    {
        if (e.Source is Control { DataContext: MatchRow row } && DataContext is MatchesViewModel viewModel)
            viewModel.OpenCommand.Execute(row);
    }
}
