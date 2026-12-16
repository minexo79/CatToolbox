using System.Collections.Specialized;
using System.ComponentModel;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Threading;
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
        if (_scrollQueued) return;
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
            if (Clipboard.ContainsText()) await model.PasteAsync(Clipboard.GetText());
            return;
        }

        if (key == Key.C && modifiers == (ModifierKeys.Control | ModifierKeys.Shift))
        {
            e.Handled = true;
            Clipboard.SetText(model.ScreenText());
            return;
        }

        if (await model.SendKeyAsync(key, modifiers)) e.Handled = true;
    }

    private async void OnScreenTextInput(object sender, TextCompositionEventArgs e)
    {
        if (Model is not { } model) return;
        e.Handled = true;
        await model.SendTextAsync(e.Text);
    }
}
