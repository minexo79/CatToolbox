using Avalonia.Controls;
using Avalonia.Interactivity;
using CatToolBox.App.ViewModels.Terminals;

namespace CatToolBox.Mac.Views.Terminals;

/// <summary>Shows the monitor's command pages and editor.</summary>
public partial class PredefinedCommandsView : UserControl
{
    /// <summary>Initializes the predefined commands panel.</summary>
    public PredefinedCommandsView() => InitializeComponent();

    // Popup items inherit the slot, not the panel. Dispatch to the commands of this monitor.
    private void OnSend(object? sender, RoutedEventArgs e)
    {
        if (sender is MenuItem { DataContext: CommandSlot slot } && DataContext is PredefinedCommandsViewModel model)
            model.SendSlotCommand.Execute(slot);
    }

    private void OnToSendBox(object? sender, RoutedEventArgs e)
    {
        if (sender is MenuItem { DataContext: CommandSlot slot } && DataContext is PredefinedCommandsViewModel model)
            model.CopyToSendBoxCommand.Execute(slot);
    }

    private async void OnCopy(object? sender, RoutedEventArgs e)
    {
        if (sender is MenuItem { DataContext: CommandSlot { Command: { } command } })
            await TerminalClipboard.CopyAsync(this, command.Data);
    }

    private void OnEdit(object? sender, RoutedEventArgs e)
    {
        if (sender is MenuItem { DataContext: CommandSlot slot } && DataContext is PredefinedCommandsViewModel model)
            model.EditCommand.Execute(slot);
    }

    private void OnRemove(object? sender, RoutedEventArgs e)
    {
        if (sender is MenuItem { DataContext: CommandSlot slot } && DataContext is PredefinedCommandsViewModel model)
            model.RemoveCommand.Execute(slot);
    }
}
