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

    private void ScrollToEnd()
    {
        if (Output.Items.Count > 0) Output.ScrollIntoView(Output.Items[^1]);
    }

    // Ctrl+C with text selected copies it; with nothing selected it is the interrupt key.
    private void OnInputKeyDown(object sender, KeyEventArgs e)
    {
        if (e.Key != Key.C || Keyboard.Modifiers != ModifierKeys.Control || Input.SelectionLength > 0 || Model is not { } model) return;
        if (model.SendCtrlCCommand.CanExecute(null)) model.SendCtrlCCommand.Execute(null);
        e.Handled = true;
    }
}
