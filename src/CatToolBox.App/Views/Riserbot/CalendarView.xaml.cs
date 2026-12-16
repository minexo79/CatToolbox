using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using CatToolBox.App.ViewModels.Riserbot;

namespace CatToolBox.App.Views.Riserbot;

public partial class CalendarView : UserControl
{
    public CalendarView() => InitializeComponent();

    // PasswordBox.Password cannot be data-bound; hand it over on focus loss or Enter, then empty the box.
    private void OnSecretLostFocus(object sender, RoutedEventArgs e) => Submit();

    private void OnSecretKeyDown(object sender, KeyEventArgs e)
    {
        if (e.Key == Key.Enter)
            Submit();
    }

    private void Submit()
    {
        (DataContext as CalendarViewModel)?.SaveGoogleSecret(SecretBox.Password);
        SecretBox.Clear();
    }
}
