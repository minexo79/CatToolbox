using System.Collections.Specialized;
using System.ComponentModel;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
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
        if (Model is not { } model) return;
        ((INotifyCollectionChanged)model.Document.Lines).CollectionChanged += OnLinesChanged;
        ScrollToEnd();
    }

    private void OnUnloaded(object sender, RoutedEventArgs e)
    {
        if (Model is not { } model) return;
        ((INotifyCollectionChanged)model.Document.Lines).CollectionChanged -= OnLinesChanged;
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

    private void ScrollToEnd() => Scroller.ScrollToEnd();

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
