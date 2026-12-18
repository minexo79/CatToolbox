using System.Collections.Specialized;
using System.Windows;
using System.Windows.Controls;
using System.Runtime.InteropServices;
using System.Windows.Input;
using System.Windows.Threading;
using CatToolBox.App.Terminals;
using CatToolBox.App.ViewModels.Terminals;
using Microsoft.Win32;

namespace CatToolBox.App.Views.Terminals;

public partial class SerialMonitorView : UserControl
{
    private INotifyCollectionChanged? _rows;
    private bool _scrollQueued;

    public SerialMonitorView()
    {
        InitializeComponent();
        Loaded += OnLoaded;
        Unloaded += OnUnloaded;
    }

    private SerialMonitorViewModel? Model => DataContext as SerialMonitorViewModel;

    private void OnLoaded(object sender, RoutedEventArgs e)
    {
        // an extra window already names itself in its title bar
        PageTitle.Visibility = Window.GetWindow(this) is TerminalWindow ? Visibility.Collapsed : Visibility.Visible;
        if (Model is not { } model) return;
        model.PickSavePath = PickSavePath;
        _rows = model.VisibleRows;
        _rows.CollectionChanged += OnRowsChanged;
        ScrollToEnd();
    }

    private void OnUnloaded(object sender, RoutedEventArgs e)
    {
        if (_rows is not null) _rows.CollectionChanged -= OnRowsChanged;
        _rows = null;
    }

    // New rows arrive in bursts; one scroll per burst keeps the list light.
    private void OnRowsChanged(object? sender, NotifyCollectionChangedEventArgs e)
    {
        if (_scrollQueued || Model is not { AutoScroll: true }) return;
        _scrollQueued = true;
        Dispatcher.BeginInvoke(DispatcherPriority.Background, () =>
        {
            _scrollQueued = false;
            ScrollToEnd();
        });
    }

    private void ScrollToEnd()
    {
        if (Model is { AutoScroll: true } && List.Items.Count > 0)
            List.ScrollIntoView(List.Items[^1]);
    }

    // Shift+F1…F12 sends a predefined command, Alt+Shift+F1…F12 puts it into the send box. (With Alt held, WPF reports the key as a system key.)
    private void OnPreviewKey(object sender, KeyEventArgs e)
    {
        var key = e.Key == Key.System ? e.SystemKey : e.Key;
        if (key is < Key.F1 or > Key.F12 || Model is not { } model || model.Predefined.IsEditing) return;
        var position = key - Key.F1;
        switch (Keyboard.Modifiers)
        {
            case ModifierKeys.Shift:
                e.Handled = true;
                if (!e.IsRepeat) _ = model.Predefined.SendAtAsync(position);
                break;
            case ModifierKeys.Alt | ModifierKeys.Shift:
                e.Handled = true;
                model.Predefined.CopyAt(position);
                break;
        }
    }

    private void OnSlotMenuOpening(object sender, ContextMenuEventArgs e)
    {
        // a context menu is outside the visual tree: hand it the slot its items act on
        if (sender is FrameworkElement { ContextMenu: { } menu } button) menu.DataContext = button.DataContext;
    }

    private static CommandSlot? SlotOf(object sender) => (sender as FrameworkElement)?.DataContext as CommandSlot;

    private void OnSlotSend(object sender, RoutedEventArgs e)
    {
        if (SlotOf(sender) is { } slot) Model?.Predefined.SendSlotCommand.Execute(slot);
    }

    private void OnSlotToSendBox(object sender, RoutedEventArgs e)
    {
        if (SlotOf(sender) is { } slot) Model?.Predefined.CopyToSendBoxCommand.Execute(slot);
    }

    private void OnSlotCopy(object sender, RoutedEventArgs e)
    {
        if (SlotOf(sender)?.Command is { } command) SetClipboard(command.Data);
    }

    private void OnSlotEdit(object sender, RoutedEventArgs e)
    {
        if (SlotOf(sender) is { } slot) Model?.Predefined.EditCommand.Execute(slot);
    }

    private void OnSlotRemove(object sender, RoutedEventArgs e)
    {
        if (SlotOf(sender) is { } slot) Model?.Predefined.RemoveCommand.Execute(slot);
    }

    private void OnRowsMenuOpening(object sender, ContextMenuEventArgs e) => CopyRowsItem.IsEnabled = List.SelectedItems.Count > 0;

    private void OnCopyRows(object sender, RoutedEventArgs e) => SetClipboard(SelectedRowsText());

    private void OnCopyRowsCommand(object sender, ExecutedRoutedEventArgs e) => SetClipboard(SelectedRowsText());

    private void OnSelectAllRows(object sender, RoutedEventArgs e) => List.SelectAll();

    /// <summary>The selected rows as they are shown, top to bottom whatever order they were clicked in.</summary>
    internal string SelectedRowsText()
    {
        if (Model is not { } model) return "";
        var selected = List.SelectedItems.OfType<TerminalRow>().ToHashSet(ReferenceEqualityComparer.Instance);
        return string.Join(Environment.NewLine, List.Items.OfType<TerminalRow>().Where(row => selected.Contains(row)).Select(model.Format));
    }

    // Another program can hold the clipboard for a moment; that must not take the app down.
    private static void SetClipboard(string text)
    {
        if (text.Length == 0) return;
        try { Clipboard.SetText(text); }
        catch (ExternalException) { }
    }

    private Task<string?> PickSavePath()
    {
        var dialog = new SaveFileDialog
        {
            Title = Localization.Translator.Instance.Get("Terminal.Save.Title"),
            Filter = Localization.Translator.Instance.Get("Terminal.Save.Filter"),
            FileName = $"serial-{DateTime.Now:yyyyMMdd-HHmmss}.txt",
        };
        return Task.FromResult(dialog.ShowDialog() == true ? dialog.FileName : null);
    }
}
