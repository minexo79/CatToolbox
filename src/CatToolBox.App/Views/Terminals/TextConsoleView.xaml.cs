using System.Collections.Specialized;
using System.ComponentModel;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Documents;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Threading;
using CatToolBox.App.Terminals;
using CatToolBox.App.ViewModels.Terminals;

namespace CatToolBox.App.Views.Terminals;

public partial class TextConsoleView : UserControl
{
    private bool _scrollQueued;

    public TextConsoleView()
    {
        InitializeComponent();
        Loaded += OnLoaded;
        Unloaded += OnUnloaded;
    }

    private TextConsoleViewModel? Model => DataContext as TextConsoleViewModel;

    private void OnLoaded(object sender, RoutedEventArgs e)
    {
        // an extra window already names itself in its title bar
        PageTitle.Visibility = Window.GetWindow(this) is TerminalWindow ? Visibility.Collapsed : Visibility.Visible;
        if (Model is not { } model) return;
        ((INotifyCollectionChanged)model.Document.Lines).CollectionChanged += OnLinesChanged;
        model.PropertyChanged += OnModelChanged;
        _charWidth = 0;   // the text size may have changed while this page was not showing
        ScrollToEnd();
    }

    private void OnUnloaded(object sender, RoutedEventArgs e)
    {
        if (Model is not { } model) return;
        ((INotifyCollectionChanged)model.Document.Lines).CollectionChanged -= OnLinesChanged;
        model.PropertyChanged -= OnModelChanged;
    }

    // Another text size means another number of columns and rows: measure again and tell the device.
    private void OnModelChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName is not (nameof(TextConsoleViewModel.FontSize) or null or "")) return;
        _charWidth = 0;
        QueueFit();
    }

    private void OnLinesChanged(object? sender, NotifyCollectionChangedEventArgs e)
    {
        if (_scrollQueued || _dragFrom is not null) return;   // do not scroll away under a selection being dragged
        _scrollQueued = true;
        Dispatcher.BeginInvoke(DispatcherPriority.Background, () =>
        {
            _scrollQueued = false;
            ScrollToEnd();
        });
    }

    private void ScrollToEnd()
    {
        if (Model is { Document.IsFullScreen: true } model)
        {
            // a full-screen program owns the whole grid: keep its cursor in view instead of jumping to the bottom
            if (Output.ItemContainerGenerator.ContainerFromIndex(model.Document.CursorRow) is FrameworkElement row) row.BringIntoView();
            return;
        }

        Scroller.ScrollToEnd();
    }

    // How many characters fit: the screen size the device is told about. Measured from the real font, so programs lay themselves out to fit.
    private const double ReservedWidth = 16 + 20;   // the lines' margin and the vertical scroll bar
    private const double ReservedHeight = 8;
    private readonly DispatcherTimer _fitTimer = new() { Interval = TimeSpan.FromMilliseconds(150) };
    private double _charWidth;

    private void OnScreenSizeChanged(object sender, SizeChangedEventArgs e) => QueueFit();

    private void QueueFit()
    {
        _fitTimer.Tick -= OnFit;
        _fitTimer.Tick += OnFit;
        _fitTimer.Stop();
        _fitTimer.Start();
    }

    private async void OnFit(object? sender, EventArgs e)
    {
        _fitTimer.Stop();
        if (Model is not { } model || Scroller.ActualWidth <= 0) return;

        if (_charWidth <= 0)
        {
            var text = new FormattedText("0123456789", System.Globalization.CultureInfo.InvariantCulture, FlowDirection.LeftToRight,
                new Typeface(new FontFamily("Consolas, Microsoft JhengHei UI"), FontStyles.Normal, FontWeights.Normal, FontStretches.Normal),
                model.FontSize, Brushes.Black, VisualTreeHelper.GetDpi(this).PixelsPerDip);
            _charWidth = text.WidthIncludingTrailingWhitespace / 10;
        }

        var columns = (int)((Scroller.ActualWidth - ReservedWidth) / _charWidth);
        var rows = (int)((Scroller.ActualHeight - ReservedHeight) / model.LineHeight);
        await model.ResizeScreenAsync(columns, rows);
        ScrollToEnd();
    }

    private void OnScreenMouseDown(object sender, MouseButtonEventArgs e) => Screen.Focus();

    // Selecting text with the mouse: drag over the lines, or double-click a word. The document keeps and draws the selection.
    private ConsolePoint? _dragFrom;

    private void OnSelectionStart(object sender, MouseButtonEventArgs e)
    {
        if (Model is not { } model || IsOnScrollBar(e.OriginalSource as DependencyObject)) return;
        Screen.Focus();
        e.Handled = true;

        model.Document.ClearSelection();
        if (PointAt(e.GetPosition(Output)) is not { } at) return;
        if (e.ClickCount == 2)
        {
            model.Document.SelectWord(at);
            return;
        }

        _dragFrom = at;
        Scroller.CaptureMouse();
    }

    private void OnSelectionMove(object sender, MouseEventArgs e)
    {
        if (Model is not { } model || _dragFrom is not { } from) return;
        if (e.LeftButton != MouseButtonState.Pressed)
        {
            EndDrag();
            return;
        }

        var y = e.GetPosition(Scroller).Y;
        if (y < 0) Scroller.LineUp();
        else if (y > Scroller.ActualHeight) Scroller.LineDown();
        if (PointAt(e.GetPosition(Output)) is { } to) model.Document.Select(from, to);
    }

    private void OnSelectionEnd(object sender, MouseButtonEventArgs e) => EndDrag();

    private void EndDrag()
    {
        _dragFrom = null;
        if (Scroller.IsMouseCaptured) Scroller.ReleaseMouseCapture();
    }

    private static bool IsOnScrollBar(DependencyObject? source)
    {
        for (var node = source; node is not null; node = node is Visual ? VisualTreeHelper.GetParent(node) : LogicalTreeHelper.GetParent(node))
            if (node is System.Windows.Controls.Primitives.ScrollBar) return true;
        return false;
    }

    // The place in the text nearest to a point given in Output's coordinates.
    internal ConsolePoint? PointAt(Point point)
    {
        if (Model is not { } model || model.Document.Lines.Count == 0) return null;
        var lines = model.Document.Lines;

        // the rows are stacked top to bottom: find the first one that ends below the point
        int low = 0, high = lines.Count - 1;
        while (low < high)
        {
            var middle = (low + high) / 2;
            if (Output.ItemContainerGenerator.ContainerFromIndex(middle) is not FrameworkElement row) return null;
            if (row.TranslatePoint(new Point(0, row.ActualHeight), Output).Y > point.Y) high = middle;
            else low = middle + 1;
        }

        if (Output.ItemContainerGenerator.ContainerFromIndex(low) is not FrameworkElement container
            || VisualTreeHelper.GetChildrenCount(container) == 0
            || VisualTreeHelper.GetChild(container, 0) is not TextBlock block) return null;

        var line = lines[low];
        var local = Output.TranslatePoint(point, block);
        if (local.Y < 0) return new ConsolePoint(line, 0);
        if (local.Y >= block.ActualHeight) return new ConsolePoint(line, line.Length);
        if (block.GetPositionFromPoint(local, snapToText: true) is not { } position) return new ConsolePoint(line, 0);
        return new ConsolePoint(line, Math.Min(line.Length, new TextRange(block.ContentStart, position).Text.Length));
    }

    private void OnScreenMenuOpening(object sender, ContextMenuEventArgs e)
    {
        if (Model is not { } model) return;
        CopyItem.IsEnabled = model.Document.HasSelection;
        PasteItem.IsEnabled = model.Session.IsConnected && ClipboardText() is not null;
    }

    private void OnCopyClick(object sender, RoutedEventArgs e)
    {
        if (Model is { } model) CopySelection(model);
        Screen.Focus();
    }

    private async void OnPasteClick(object sender, RoutedEventArgs e)
    {
        Screen.Focus();
        if (Model is { } model && ClipboardText() is { } text) await model.PasteAsync(text);
    }

    private void OnSelectAllClick(object sender, RoutedEventArgs e)
    {
        Model?.Document.SelectAll();
        Screen.Focus();
    }

    private static void CopySelection(TextConsoleViewModel model)
    {
        SetClipboard(model.Document.SelectedText());
        model.Document.ClearSelection();
    }

    // Another program can hold the clipboard for a moment; that must not take the app down.
    private static void SetClipboard(string text)
    {
        if (text.Length == 0) return;
        try { Clipboard.SetText(text); }
        catch (ExternalException) { }
    }

    private static string? ClipboardText()
    {
        try { return Clipboard.ContainsText() ? Clipboard.GetText() : null; }
        catch (ExternalException) { return null; }
    }

    // Terminal keys (Enter, arrows, Ctrl+C …) go to the device as their codes; plain characters arrive through the text input event.
    private async void OnScreenKeyDown(object sender, KeyEventArgs e)
    {
        if (Model is not { } model) return;
        var key = e.Key == Key.System ? e.SystemKey : e.Key;
        var modifiers = Keyboard.Modifiers;

        if (key == Key.V && modifiers == ModifierKeys.Control || key == Key.V && modifiers == (ModifierKeys.Control | ModifierKeys.Shift)
            || key == Key.Insert && modifiers == ModifierKeys.Shift)
        {
            e.Handled = true;
            if (ClipboardText() is { } text) await model.PasteAsync(text);
            return;
        }

        // With text selected Ctrl+C copies it; without a selection it stays the interrupt key.
        if (model.Document.HasSelection && key is Key.C or Key.Insert && modifiers == ModifierKeys.Control)
        {
            e.Handled = true;
            CopySelection(model);
            return;
        }

        if (key == Key.C && modifiers == (ModifierKeys.Control | ModifierKeys.Shift))
        {
            e.Handled = true;
            if (model.Document.HasSelection) CopySelection(model);
            else SetClipboard(model.ScreenText());
            return;
        }

        if (WpfKeys.ToTerminal(key) is { } terminalKey && await model.SendKeyAsync(terminalKey, WpfKeys.ToTerminal(modifiers)))
        {
            e.Handled = true;
            model.Document.ClearSelection();
        }
    }

    private async void OnScreenTextInput(object sender, TextCompositionEventArgs e)
    {
        if (Model is not { } model) return;
        e.Handled = true;
        model.Document.ClearSelection();
        await model.SendTextAsync(e.Text);
    }
}
