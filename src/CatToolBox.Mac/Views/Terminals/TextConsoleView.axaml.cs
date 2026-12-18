using System.Collections.Specialized;
using System.ComponentModel;
using System.Globalization;
using System.Runtime.InteropServices;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Documents;
using Avalonia.Controls.Primitives;
using Avalonia.Data.Converters;
using Avalonia.Input;
using Avalonia.Input.Platform;
using Avalonia.Input.TextInput;
using Avalonia.Interactivity;
using Avalonia.Media;
using Avalonia.Media.Immutable;
using Avalonia.Threading;
using Avalonia.VisualTree;
using CatToolBox.App.Terminals;
using CatToolBox.App.ViewModels.Terminals;
using CatToolBox.Core.Terminals;
using CatToolBox.Mac.Terminals;

namespace CatToolBox.Mac.Views.Terminals;

/// <summary>Renders the remote terminal and routes keys, committed text and pointer selections.</summary>
public partial class TextConsoleView : UserControl
{
    private TextConsoleViewModel? _model;
    private ConsolePoint? _dragFrom;
    private bool _scrollQueued;
    private bool _fitQueued;
    private readonly ConsoleInputClient _input;

    /// <summary>Initializes the console screen and its input method client.</summary>
    public TextConsoleView()
    {
        InitializeComponent();
        _input = new ConsoleInputClient(this);
        Screen.TextInputMethodClientRequested += (_, e) => e.Client = _input;
        Loaded += OnLoaded;
        Unloaded += OnUnloaded;
    }

    private void OnLoaded(object? sender, RoutedEventArgs e)
    {
        WindowStatus.IsVisible = TopLevel.GetTopLevel(this) is TerminalWindow;
        PageTitle.IsVisible = !WindowStatus.IsVisible;
        if (DataContext is not TextConsoleViewModel model) return;
        _model = model;
        model.Document.Lines.CollectionChanged += OnLinesChanged;
        model.PropertyChanged += OnModelChanged;
        QueueFit();
    }

    private void OnUnloaded(object? sender, RoutedEventArgs e)
    {
        if (_model is null) return;
        _model.Document.Lines.CollectionChanged -= OnLinesChanged;
        _model.PropertyChanged -= OnModelChanged;
        _model = null;
        _dragFrom = null;
    }

    private void OnModelChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName is nameof(TextConsoleViewModel.FontSize) or null or "") QueueFit();
    }

    private void OnScreenSizeChanged(object? sender, SizeChangedEventArgs e) => QueueFit();

    // Wait for layout and font bindings to settle before measuring the actual terminal viewport.
    private void QueueFit()
    {
        if (_fitQueued) return;
        _fitQueued = true;
        Dispatcher.UIThread.Post(FitScreen, DispatcherPriority.Background);
    }

    private async void FitScreen()
    {
        _fitQueued = false;
        if (_model is not { } model || Scroller.Viewport.Width <= 0) return;
        var sample = new FormattedText("0123456789", CultureInfo.InvariantCulture, FlowDirection.LeftToRight,
            new Typeface(Output.FontFamily), model.FontSize, Brushes.Black);
        var width = sample.WidthIncludingTrailingWhitespace / 10;
        var columns = (int)((Scroller.Viewport.Width - Output.Margin.Left - Output.Margin.Right) / width);
        var rows = (int)((Scroller.Viewport.Height - Output.Margin.Top - Output.Margin.Bottom) / model.LineHeight);
        await model.ResizeScreenAsync(columns, rows);
        ScrollToEnd();
    }

    private void OnLinesChanged(object? sender, NotifyCollectionChangedEventArgs e)
    {
        if (_scrollQueued || _dragFrom is not null) return;
        _scrollQueued = true;
        Dispatcher.UIThread.Post(ScrollToEnd, DispatcherPriority.Background);
    }

    private void ScrollToEnd()
    {
        _scrollQueued = false;
        if (_model is not { } model || _dragFrom is not null) return;
        if (model.Document.IsFullScreen) Output.ScrollIntoView(model.Document.CursorRow);
        else Scroller.ScrollToEnd();
        _input.UpdateCursor();
    }

    private void OnPointerDown(object? sender, PointerPressedEventArgs e)
    {
        if (_model is not { } model || (e.Source as Visual)?.FindAncestorOfType<ScrollBar>(true) is not null) return;
        Screen.Focus();
        if (!e.GetCurrentPoint(Screen).Properties.IsLeftButtonPressed) return;
        e.Handled = true;
        model.Document.ClearSelection();
        if (PointAt(e.GetPosition(Output)) is not { } at) return;
        if (e.ClickCount == 2) model.Document.SelectWord(at);
        else
        {
            _dragFrom = at;
            e.Pointer.Capture(Screen);
        }
    }

    private void OnSelectionMove(object? sender, PointerEventArgs e)
    {
        if (_model is not { } model || _dragFrom is not { } from) return;
        var y = e.GetPosition(Scroller).Y;
        if (y < 0) Scroller.LineUp();
        else if (y > Scroller.Bounds.Height) Scroller.LineDown();
        if (PointAt(e.GetPosition(Output)) is { } to) model.Document.Select(from, to);
    }

    private void OnSelectionEnd(object? sender, PointerReleasedEventArgs e)
    {
        if (_dragFrom is null) return;
        _dragFrom = null;
        e.Pointer.Capture(null);
    }

    private void OnCaptureLost(object? sender, PointerCaptureLostEventArgs e) => _dragFrom = null;

    // Search only realized rows, then let the text layout account for wrapping, fallback fonts and graphemes.
    private ConsolePoint? PointAt(Point point)
    {
        if (Output.ItemsPanelRoot is not VirtualizingStackPanel panel || panel.FirstRealizedIndex < 0) return null;
        int low = panel.FirstRealizedIndex, high = panel.LastRealizedIndex;
        while (low < high)
        {
            var middle = (low + high) / 2;
            if (Output.ContainerFromIndex(middle) is not { } row) return null;
            if (row.TranslatePoint(new Point(0, row.Bounds.Height), Output)?.Y > point.Y) high = middle;
            else low = middle + 1;
        }
        if (BlockAt(low) is not { DataContext: ConsoleLine line } block || Output.TranslatePoint(point, block) is not { } local) return null;
        if (local.Y < 0) return new ConsolePoint(line, 0);
        if (local.Y >= block.Bounds.Height) return new ConsolePoint(line, line.Length);
        return new ConsolePoint(line, Math.Min(line.Length, block.TextLayout.HitTestPoint(local).TextPosition));
    }

    private TextBlock? BlockAt(int row) => Output.ContainerFromIndex(row)?.FindDescendantOfType<TextBlock>();

    private async void OnMenuOpening(object? sender, CancelEventArgs e)
    {
        CopyItem.IsEnabled = _model?.Document.HasSelection == true;
        PasteItem.IsEnabled = _model?.Session.IsConnected == true && await TerminalClipboard.ReadAsync(this) is not null;
    }

    private async void OnCopy(object? sender, RoutedEventArgs e) => await CopyAsync();
    private async void OnPaste(object? sender, RoutedEventArgs e) => await PasteAsync();

    private void OnSelectAll(object? sender, RoutedEventArgs e)
    {
        _model?.Document.SelectAll();
        Screen.Focus();
    }

    private async Task CopyAsync()
    {
        Screen.Focus();
        if (_model?.Document is not { HasSelection: true } document) return;
        var text = document.SelectedText();
        document.ClearSelection();
        await TerminalClipboard.CopyAsync(this, text);
    }

    private async Task PasteAsync()
    {
        Screen.Focus();
        if (_model is { Session.IsConnected: true } model && await TerminalClipboard.ReadAsync(this) is { } text)
            await model.PasteAsync(text);
    }

    private async void OnScreenKeyDown(object? sender, KeyEventArgs e)
    {
        if (_model is not { } model) return;
        if (e.KeyModifiers == KeyModifiers.Meta && e.Key is Key.C or Key.V)
        {
            e.Handled = true;
            if (e.Key == Key.C) await CopyAsync();
            else await PasteAsync();
            return;
        }

        // Ctrl+C remains a device interrupt even during a selection. Ordinary characters return false
        // synchronously; for an asynchronous write swallow the key before focus navigation can run.
        if (AvaloniaKeys.ToTerminal(e.Key) is not { } key) return;
        var sent = model.SendKeyAsync(key, AvaloniaKeys.ToTerminal(e.KeyModifiers));
        if (!sent.IsCompleted) e.Handled = true;
        if (await sent)
        {
            e.Handled = true;
            model.Document.ClearSelection();
        }
    }

    private async void OnScreenTextInput(object? sender, TextInputEventArgs e)
    {
        if (_model is not { } model || string.IsNullOrEmpty(e.Text)) return;
        e.Handled = true;
        model.Document.ClearSelection();
        await model.SendTextAsync(e.Text);
    }

    // The remote echo is not editable local text. Show marked text beside the cursor but forward only
    // committed TextInput events, so an IME conversion never sends its intermediate characters.
    private sealed class ConsoleInputClient(TextConsoleView view) : TextInputMethodClient
    {
        public override Visual TextViewVisual => view.Scroller;
        public override bool SupportsPreedit => true;
        public override bool SupportsSurroundingText => false;
        public override string SurroundingText => "";
        public override TextSelection Selection { get; set; }
        public override Rect CursorRectangle
        {
            get
            {
                if (view._model?.Document is not { } document || view.BlockAt(document.CursorRow) is not { DataContext: ConsoleLine line } block)
                    return default;
                var cursor = block.TextLayout.HitTestTextPosition(line.CursorColumn ?? line.Length);
                return new Rect(block.TranslatePoint(cursor.Position, view.Scroller) ?? default, cursor.Size);
            }
        }

        public void UpdateCursor() => RaiseCursorRectangleChanged();

        public override void SetPreeditText(string? text)
        {
            view.Preedit.Text = text;
            if (string.IsNullOrEmpty(text)) return;
            var position = CursorRectangle.Position;
            Canvas.SetLeft(view.Preedit, position.X);
            Canvas.SetTop(view.Preedit, position.Y);
            UpdateCursor();
        }
    }
}

/// <summary>Converts the document's styled cells, including cursor and selection, to terminal text runs.</summary>
public sealed class AnsiRunsConverter : IValueConverter
{
    private static readonly IBrush[] Palette = new[]
    {
        "#000000", "#CD3131", "#0DBC79", "#E5E510", "#2472C8", "#BC3FBC", "#11A8CD", "#E5E5E5",
        "#666666", "#F14C4C", "#23D18B", "#F5F543", "#3B8EEA", "#D670D6", "#29B8DB", "#FFFFFF",
    }.Select(hex => new ImmutableSolidColorBrush(Color.Parse(hex))).ToArray();

    /// <inheritdoc/>
    public object? Convert(object? value, Type targetType, object? parameter, CultureInfo culture)
    {
        if (value is not IReadOnlyList<AnsiRun> runs) return null;
        var result = new InlineCollection();
        foreach (var run in runs)
        {
            var inline = new Run(run.Text);
            var style = run.Style;
            var foreground = style.Reverse ? style.Background ?? 0 : style.Foreground;
            var background = style.Reverse ? style.Foreground ?? 7 : style.Background;
            if (foreground is >= 0 and < 16) inline.Foreground = Palette[foreground.Value];
            if (background is >= 0 and < 16) inline.Background = Palette[background.Value];
            if (style.Bold) inline.FontWeight = FontWeight.Bold;
            result.Add(inline);
        }
        return result;
    }

    /// <inheritdoc/>
    public object ConvertBack(object? value, Type targetType, object? parameter, CultureInfo culture) => throw new NotSupportedException();
}

/// <summary>Shares clipboard access across the two terminal pages. A busy system clipboard must not end a session.</summary>
internal static class TerminalClipboard
{
    internal static async Task CopyAsync(Control owner, string text)
    {
        if (text.Length == 0 || TopLevel.GetTopLevel(owner)?.Clipboard is not { } clipboard) return;
        try { await clipboard.SetTextAsync(text); }
        catch (ExternalException) { }
    }

    internal static async Task<string?> ReadAsync(Control owner)
    {
        if (TopLevel.GetTopLevel(owner)?.Clipboard is not { } clipboard) return null;
        try { return await clipboard.TryGetTextAsync(); }
        catch (ExternalException) { return null; }
    }
}
