using Avalonia.Controls;
using Avalonia.Data;
using Avalonia.Input;
using Avalonia.Interactivity;
using CatToolBox.App.ViewModels.Riserbot;

namespace CatToolBox.Mac.Views.Riserbot;

/// <summary>Edits riserbotd's weather settings and finds cities by name.</summary>
public partial class WeatherView : UserControl
{
    /// <summary>Initializes a new instance of the WeatherView class.</summary>
    public WeatherView() => InitializeComponent();

    // Read the Pi again each time the tab opens: its own screen can change units and interval.
    // A failed read leaves the form disabled and the reload button available.
    private async void OnReload(object? sender, RoutedEventArgs e)
    {
        if (DataContext is WeatherViewModel vm)
            await vm.LoadAsync();
    }

    // Each change writes to the Pi, so commit only on Enter or focus loss, never after each keystroke.
    private void OnTextKeyDown(object? sender, KeyEventArgs e)
    {
        if (e.Key == Key.Enter && sender is TextBox input)
        {
            BindingOperations.GetBindingExpressionBase(input, TextBox.TextProperty)?.UpdateSource();
            e.Handled = true;
        }
    }
}
