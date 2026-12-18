using Avalonia.Controls;
using Avalonia.Interactivity;
using CatToolBox.App.ViewModels;

namespace CatToolBox.Mac.Views;

/// <summary>The settings page: general, terminals, notifications, post alerts and RiserBot.</summary>
public partial class SettingsPageView : UserControl
{
    /// <summary>Initializes a new instance of the SettingsPageView class.</summary>
    public SettingsPageView() => InitializeComponent();

    // The token is write-only. Hand it over when the box loses focus, then empty the box (a blank value keeps the stored token).
    private void OnTokenLostFocus(object? sender, RoutedEventArgs e)
    {
        if (DataContext is SettingsPageViewModel viewModel)
            viewModel.Alerts.SaveToken(TokenBox.Text ?? "");
        TokenBox.Clear();
    }

    private void OnRiserbotTokenLostFocus(object? sender, RoutedEventArgs e)
    {
        if (DataContext is SettingsPageViewModel viewModel)
            viewModel.Riserbot.SaveToken(RiserbotTokenBox.Text ?? "");
        RiserbotTokenBox.Clear();
    }
}
