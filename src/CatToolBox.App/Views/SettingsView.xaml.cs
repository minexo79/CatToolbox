using System.Windows;
using System.Windows.Controls;
using CatToolBox.App.ViewModels;

namespace CatToolBox.App.Views;

public partial class SettingsView : UserControl
{
    public SettingsView() => InitializeComponent();

    // PasswordBox.Password cannot be data-bound; hand it over when the box loses focus, then empty the box.
    private void OnTokenLostFocus(object sender, RoutedEventArgs e)
    {
        if (DataContext is SettingsPageViewModel viewModel)
            viewModel.Alerts.SaveToken(TokenBox.Password);
        TokenBox.Clear();
    }

    private void OnRiserbotTokenLostFocus(object sender, RoutedEventArgs e)
    {
        if (DataContext is SettingsPageViewModel viewModel)
            viewModel.Riserbot.SaveToken(RiserbotTokenBox.Password);
        RiserbotTokenBox.Clear();
    }

    private void OnLlmKeyLostFocus(object sender, RoutedEventArgs e)
    {
        if (DataContext is SettingsPageViewModel viewModel)
            viewModel.Meeting.SetKey(LlmKeyBox.Password);
        LlmKeyBox.Clear();
    }
}
