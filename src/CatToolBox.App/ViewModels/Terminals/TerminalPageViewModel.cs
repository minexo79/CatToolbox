using System.ComponentModel;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using CatToolBox.App.Localization;
using CatToolBox.App.Services;
using CatToolBox.App.Terminals;
using CatToolBox.Core.Abstractions;
using CatToolBox.Core.Terminals;

namespace CatToolBox.App.ViewModels.Terminals;

/// <summary>
/// What the serial monitor and the text console share: one <see cref="TransportSession"/> with its connection form and
/// status line, disconnecting, "new window" and "save settings".
/// </summary>
public abstract partial class TerminalPageViewModel : ObservableObject, IPageStatus, IAsyncDisposable
{
    private readonly ISettingsService _settings;
    private readonly EventHandler _languageChanged;

    protected TerminalPageViewModel(TransportSession session, ISettingsService settings, ISerialPortCatalog catalog, IUiDispatcher ui,
        bool allowSsh, TransportKind kind, Func<TerminalSettings, TransportKind, TerminalSettings> storeKind)
    {
        Session = session;
        _settings = settings;
        Settings = new TransportSettingsViewModel(settings, catalog, allowSsh, kind, chosen => Edit(t => storeKind(t, chosen)));
        session.MaxRows = settings.Current.Terminals.BufferLines;
        session.PropertyChanged += (_, e) => ui.Post(() => OnSessionChanged(e.PropertyName));
        settings.Changed += (_, _) => ui.Post(() => OnPropertyChanged(string.Empty));
        _languageChanged = (_, _) => ui.Post(OnLanguageChanged);
        Translator.Instance.LanguageChanged += _languageChanged;
    }

    public TransportSession Session { get; }

    public TransportSettingsViewModel Settings { get; }

    protected TerminalSettings Terminals => _settings.Current.Terminals;

    public NewLineMode NewLine
    {
        get => Terminals.NewLine;
        set => Edit(t => t with { NewLine = value });
    }

    /// <summary>Opens another window of this kind. Set by whoever creates the page or window.</summary>
    public Action OpenNewWindow { get; init; } = () => { };

    /// <summary>Writes this page's or window's settings to settings.json. Set by whoever creates it.</summary>
    public Action SaveSettings { get; init; } = () => { };

    /// <summary>True for a moment after the settings were saved, to show that they were.</summary>
    [ObservableProperty] private bool _settingsSaved;

    [RelayCommand]
    private void NewWindow() => OpenNewWindow();

    [RelayCommand]
    private async Task StoreSettingsAsync()
    {
        SaveSettings();
        SettingsSaved = true;
        await Task.Delay(TimeSpan.FromSeconds(2));
        SettingsSaved = false;
    }

    public string StatusText => TerminalStatus.Text(Session);

    public bool HasError => TerminalStatus.HasError(Session);

    protected bool CanConnect() => Session.State is TransportState.Disconnected or TransportState.Failed;

    private bool CanDisconnect() => Session.State is TransportState.Connected or TransportState.Connecting;

    [RelayCommand(CanExecute = nameof(CanDisconnect))]
    private Task DisconnectAsync() => Session.DisconnectAsync();

    /// <summary>Runs on the UI thread when anything on the session changed.</summary>
    protected virtual void OnSessionChanged(string? property)
    {
        OnPropertyChanged(nameof(StatusText));
        OnPropertyChanged(nameof(HasError));
        if (property is nameof(TransportSession.State) or nameof(TransportSession.IsConnected) or null or "")
        {
            DisconnectCommand.NotifyCanExecuteChanged();
            NotifyStateCommands();
        }
    }

    /// <summary>The page's own commands that depend on the connection state.</summary>
    protected abstract void NotifyStateCommands();

    protected virtual void OnLanguageChanged() => OnPropertyChanged(nameof(StatusText));

    protected void Edit(Func<TerminalSettings, TerminalSettings> change) =>
        _settings.Update(_settings.Current with { Terminals = change(_settings.Current.Terminals) });

    public virtual ValueTask DisposeAsync()
    {
        Translator.Instance.LanguageChanged -= _languageChanged;
        GC.SuppressFinalize(this);
        return Session.DisposeAsync();
    }
}
