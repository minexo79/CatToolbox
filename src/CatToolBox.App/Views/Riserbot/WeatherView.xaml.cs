using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using CatToolBox.App.ViewModels.Riserbot;

namespace CatToolBox.App.Views.Riserbot;

public partial class WeatherView : UserControl
{
    public WeatherView() => InitializeComponent();

    // The Pi is asked each time the tab comes into view: units and interval can also be changed on its own screen.
    private async void OnVisibleChanged(object sender, DependencyPropertyChangedEventArgs e)
    {
        if (e.NewValue is true && DataContext is WeatherViewModel vm)
            await vm.LoadAsync();
    }

    private async void OnReloadClick(object sender, RoutedEventArgs e)
    {
        if (DataContext is WeatherViewModel vm)
            await vm.LoadAsync();
    }

    // Text fields are sent when they lose focus (the binding's default) or on Enter.
    private void OnTextKeyDown(object sender, KeyEventArgs e)
    {
        if (e.Key == Key.Enter)
            ((TextBox)sender).GetBindingExpression(TextBox.TextProperty)?.UpdateSource();
    }
}
