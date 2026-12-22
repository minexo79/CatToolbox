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

    private void OnCalDavPasswordKeyDown(object sender, KeyEventArgs e)
    {
        if (e.Key == Key.Enter)
            OnCalDavAdd(sender, e);
    }

    // The password is read once, handed to the view model and cleared at once whatever the result.
    private async void OnCalDavAdd(object sender, RoutedEventArgs e)
    {
        if (DataContext is not CalendarViewModel vm)
            return;
        var password = CalDavPasswordBox.Password;
        CalDavPasswordBox.Clear();
        if (!await vm.CalDav.AddAsync(password))
            CalDavPasswordBox.Password = password;   // keep what was typed so only the wrong part needs fixing
    }
}
