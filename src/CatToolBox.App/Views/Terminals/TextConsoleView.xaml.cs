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
    private bool _syncing;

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
        model.PropertyChanged += OnModelChanged;
        ShowSecrets(model);
        ScrollToEnd();
    }

    private void OnUnloaded(object sender, RoutedEventArgs e)
    {
        if (Model is not { } model) return;
        ((INotifyCollectionChanged)model.Document.Lines).CollectionChanged -= OnLinesChanged;
        model.PropertyChanged -= OnModelChanged;
    }

    // A PasswordBox cannot be data-bound, so the two secrets are copied across by hand, in both directions.
    private void OnPasswordChanged(object sender, RoutedEventArgs e)
    {
        if (!_syncing && Model is { } model) model.Password = PasswordInput.Password;
    }

    private void OnPassphraseChanged(object sender, RoutedEventArgs e)
    {
        if (!_syncing && Model is { } model) model.Passphrase = PassphraseInput.Password;
    }

    private void OnModelChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName is nameof(TextConsoleViewModel.Password) or nameof(TextConsoleViewModel.Passphrase) && Model is { } model)
            ShowSecrets(model);
    }

    private void ShowSecrets(TextConsoleViewModel model)
    {
        _syncing = true;
        if (PasswordInput.Password != model.Password) PasswordInput.Password = model.Password;
        if (PassphraseInput.Password != model.Passphrase) PassphraseInput.Password = model.Passphrase;
        _syncing = false;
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
