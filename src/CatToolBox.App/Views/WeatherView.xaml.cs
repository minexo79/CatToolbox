using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using CatToolBox.App.ViewModels.Riserbot;

namespace CatToolBox.App.Views;

public partial class WeatherView : UserControl
{
    public WeatherView() => InitializeComponent();

    // What is still waiting for the Pi is sent when the page comes into view.
    private async void OnVisibleChanged(object sender, DependencyPropertyChangedEventArgs e)
    {
        if (e.NewValue is true && DataContext is WeatherViewModel vm)
        {
            await vm.LoadAsync();
            await vm.FlushPendingAsync();
        }
    }

    // Text fields are saved when they lose focus (the binding's default) or on Enter.
    private void OnTextKeyDown(object sender, KeyEventArgs e)
    {
        if (e.Key == Key.Enter)
            ((TextBox)sender).GetBindingExpression(TextBox.TextProperty)?.UpdateSource();
    }
}
