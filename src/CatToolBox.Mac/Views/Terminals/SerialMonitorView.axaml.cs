using System.Collections.Specialized;
using System.ComponentModel;
using System.Globalization;
using Avalonia.Controls;
using Avalonia.Controls.Documents;
using Avalonia.Data.Converters;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Media;
using Avalonia.Media.Immutable;
using Avalonia.Platform.Storage;
using Avalonia.Threading;
using CatToolBox.App.Localization;
using CatToolBox.App.Terminals;
using CatToolBox.App.ViewModels.Terminals;

namespace CatToolBox.Mac.Views.Terminals;

/// <summary>Displays the session log and routes monitor shortcuts, clipboard and save requests.</summary>
public partial class SerialMonitorView : UserControl
{
    private SerialMonitorViewModel? _model;
    private bool _scrollQueued;
    private readonly HashSet<Key> _held = [];

    /// <summary>Initializes the monitor and captures page shortcuts even while editing the send box.</summary>
    public SerialMonitorView()
    {
        InitializeComponent();
        Loaded += OnLoaded;
        Unloaded += OnUnloaded;
        AddHandler(KeyDownEvent, OnPageKey, RoutingStrategies.Tunnel);
        AddHandler(KeyUpEvent, (_, e) => _held.Remove(e.Key), RoutingStrategies.Tunnel);
        LostFocus += (_, _) => _held.Clear();
        Rows.AddHandler(KeyDownEvent, OnRowsKey, RoutingStrategies.Tunnel);
    }

    private void OnLoaded(object? sender, RoutedEventArgs e)
    {
        WindowStatus.IsVisible = TopLevel.GetTopLevel(this) is TerminalWindow;
        PageTitle.IsVisible = !WindowStatus.IsVisible;
        if (DataContext is not SerialMonitorViewModel model) return;
        _model = model;
        model.PickSavePath = PickSavePathAsync;
        model.VisibleRows.CollectionChanged += OnRowsChanged;
        ScrollToEnd();
    }

    private void OnUnloaded(object? sender, RoutedEventArgs e)
    {
        if (_model is null) return;
        _model.VisibleRows.CollectionChanged -= OnRowsChanged;
        if (_model.PickSavePath == PickSavePathAsync) _model.PickSavePath = () => Task.FromResult<string?>(null);
        _model = null;
    }

    // A session flush can append many rows. Wait for the list to take them all before scrolling once.
    private void OnRowsChanged(object? sender, NotifyCollectionChangedEventArgs e)
    {
        if (_scrollQueued || _model is not { AutoScroll: true }) return;
        _scrollQueued = true;
        Dispatcher.UIThread.Post(ScrollToEnd, DispatcherPriority.Background);
    }

    private void ScrollToEnd()
    {
        _scrollQueued = false;
        if (_model is { AutoScroll: true } && Rows.ItemCount > 0) Rows.ScrollIntoView(Rows.ItemCount - 1);
    }

    private async void OnPageKey(object? sender, KeyEventArgs e)
    {
        if (e.Key is < Key.F1 or > Key.F12 || _model?.Predefined is not { IsEditing: false } commands) return;
        var position = e.Key - Key.F1;
        switch (e.KeyModifiers)
        {
            case KeyModifiers.Shift:
                e.Handled = true;
                // A held function key repeats KeyDown; only the first press sends to the device.
                if (_held.Add(e.Key)) await commands.SendAtAsync(position);
                break;
            case KeyModifiers.Shift | KeyModifiers.Alt:
                e.Handled = true;
                commands.CopyAt(position);
                break;
        }
    }

    private async void OnRowsKey(object? sender, KeyEventArgs e)
    {
        if (e.KeyModifiers != KeyModifiers.Meta || e.Key is not (Key.C or Key.A)) return;
        e.Handled = true;
        if (e.Key == Key.A) Rows.SelectAll();
        else await CopyRowsAsync();
    }

    private void OnRowsMenuOpening(object? sender, CancelEventArgs e) => CopyRowsItem.IsEnabled = Rows.SelectedIndex >= 0;
    private void OnSelectAllRows(object? sender, RoutedEventArgs e) => Rows.SelectAll();
    private async void OnCopyRows(object? sender, RoutedEventArgs e) => await CopyRowsAsync();

    private async Task CopyRowsAsync()
    {
        if (_model is not { } model || Rows.SelectedIndex < 0) return;
        // Selection order may not match display order; use indexes so identical packets remain distinct.
        var lines = Rows.Selection.SelectedIndexes.Order().Select(index => model.Format(model.VisibleRows[index]));
        await TerminalClipboard.CopyAsync(this, string.Join(Environment.NewLine, lines));
    }

    private async Task<string?> PickSavePathAsync()
    {
        if (TopLevel.GetTopLevel(this) is not { } owner) return null;
        var translator = Translator.Instance;
        var filter = translator.Get("Terminal.Save.Filter").Split('|');
        using var file = await owner.StorageProvider.SaveFilePickerAsync(new FilePickerSaveOptions
        {
            Title = translator.Get("Terminal.Save.Title"),
            SuggestedFileName = $"serial-{DateTime.Now:yyyyMMdd-HHmmss}.txt",
            DefaultExtension = "txt",
            FileTypeChoices = [new FilePickerFileType(filter[0]) { Patterns = [filter[1]] },
                               new FilePickerFileType(filter[2]) { Patterns = [filter[3]] }],
        });
        return file?.TryGetLocalPath();
    }
}

/// <summary>Colors the row parts; the third binding redraws existing rows when the display format changes.</summary>
public sealed class MonitorRowConverter : IMultiValueConverter
{
    private static readonly IBrush Rx = new ImmutableSolidColorBrush(0xFF3B8EEA);
    private static readonly IBrush Tx = new ImmutableSolidColorBrush(0xFF23D18B);
    private static readonly IBrush Time = new ImmutableSolidColorBrush(0xFF9A9A9A);

    /// <inheritdoc/>
    public object? Convert(IList<object?> values, Type targetType, object? parameter, CultureInfo culture)
    {
        if (values is not [TerminalRow row, SerialMonitorViewModel model, int]) return null;
        var parts = model.Parts(row);
        var inlines = new InlineCollection { new Run("[") };
        var (arrow, brush) = parts.Direction switch
        {
            RowDirection.Rx => ("← ", Rx),
            RowDirection.Tx => ("→ ", Tx),
            _ => ("", Brushes.IndianRed),
        };
        inlines.Add(new Run(arrow + parts.Label) { Foreground = brush });
        if (parts.Time.Length > 0) inlines.Add(new Run(parts.Time) { Foreground = Time });
        inlines.Add(new Run("] "));
        var body = new Run(parts.Body);
        if (parts.Direction == RowDirection.Info) body.Foreground = Brushes.IndianRed;
        inlines.Add(body);
        return inlines;
    }
}
