using System.Text;
using System.Windows.Input;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using CatToolBox.App.Localization;
using CatToolBox.App.Services;
using CatToolBox.App.Terminals;
using CatToolBox.Core.Abstractions;
using CatToolBox.Core.Terminals;

namespace CatToolBox.App.ViewModels.Terminals;

/// <summary>
/// The text console page, which works like a terminal: the screen is the only place to type. Every key goes straight to the
/// device (Enter, Backspace, arrows, Ctrl+C … as the codes a terminal sends) and what the device sends back, including its own
/// echo and colours, is drawn on the screen. There is no separate input line, and the console does not echo by itself.
/// Not a full-screen terminal: programs such as vim or htop that move the cursor around are not supported.
///
/// SSH secrets: the password / key passphrase is asked for on every connection (<see cref="ISshLoginPrompt"/>), used once and
/// never kept: not in settings.json, not on disk, not in the log.
/// </summary>
public sealed partial class TextConsoleViewModel : ObservableObject, IPageStatus, IAsyncDisposable
{
    private readonly ISettingsService _settings;
    private readonly ISshLoginPrompt _login;
    private readonly EventHandler _languageChanged;
    private readonly Decoder _decoder = new UTF8Encoding(false).GetDecoder();
    private TransportKind _connectedKind;
    private (int Columns, int Rows)? _screenSize;

    public TextConsoleViewModel(TransportSession session, ISettingsService settings, ISerialPortCatalog catalog, ISshLoginPrompt login, IUiDispatcher ui)
    {
        Session = session;
        _settings = settings;
        _login = login;
        Settings = new TransportSettingsViewModel(settings, catalog, allowSsh: true, settings.Current.Terminals.ConsoleKind,
            kind => Edit(t => t with { ConsoleKind = kind }));
        _connectedKind = Settings.Kind;
        Document.MaxLines = settings.Current.Terminals.BufferLines;
        session.MaxRows = settings.Current.Terminals.BufferLines;

        session.Data += OnData;
        session.Chunk += OnRow;
        session.PropertyChanged += (_, e) => ui.Post(() => OnSessionChanged(e.PropertyName));
        settings.Changed += (_, _) => ui.Post(() => OnPropertyChanged(string.Empty));
        _languageChanged = (_, _) => ui.Post(() => OnPropertyChanged(nameof(StatusText)));
        Translator.Instance.LanguageChanged += _languageChanged;
    }

    public TransportSession Session { get; }

    public TransportSettingsViewModel Settings { get; }

    public ConsoleDocument Document { get; } = new();

    /// <summary>The line ending Enter sends on serial, TCP and UDP links (an SSH shell always gets a carriage return).</summary>
    public NewLineMode NewLine
    {
        get => _settings.Current.Terminals.NewLine;
        set => Edit(t => t with { NewLine = value });
    }

    /// <summary>Text size, set on the Settings page.</summary>
    public int FontSize => _settings.Current.Terminals.ConsoleFontSize;

    /// <summary>Height of one screen line: 17 px at the default size 13, scaled with the text size.</summary>
    public double LineHeight => Math.Round(FontSize * 17.0 / 13);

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

    private bool CanConnect() => Session.State is TransportState.Disconnected or TransportState.Failed;

    private bool CanDisconnect() => Session.State is TransportState.Connected or TransportState.Connecting;

    [RelayCommand(CanExecute = nameof(CanConnect))]
    private async Task ConnectAsync()
    {
        SshCredentials? credentials = null;
        if (Settings.Kind == TransportKind.Ssh)
        {
            var keyLogin = Settings.SshAuthMode == SshAuth.KeyFile;
            var secret = await _login.AskAsync(Settings.SshHost, Settings.SshPort, Settings.SshUser, keyLogin);
            if (secret is null) return;   // cancelled: nothing is connected and nothing is kept
            credentials = keyLogin ? new SshCredentials("", secret) : new SshCredentials(secret, "");
        }

        _connectedKind = Settings.Kind;
        var options = Settings.Options;
        if (options is SshOptions ssh && _screenSize is var (columns, rows))
            options = ssh with { Columns = columns, Rows = rows };   // the remote shell starts with the size the screen really has
        await Session.ConnectAsync(options, credentials);
    }

    [RelayCommand(CanExecute = nameof(CanDisconnect))]
    private Task DisconnectAsync() => Session.DisconnectAsync();

    [RelayCommand]
    private void Clear()
    {
        Session.Clear();
        Document.Clear();
    }

    /// <summary>
    /// Sends the code for a key press. Returns true when the key is a terminal key (so the page should swallow it),
    /// false when it is ordinary text that the text input event will deliver.
    /// </summary>
    public async Task<bool> SendKeyAsync(Key key, ModifierKeys modifiers)
    {
        var bytes = KeyEncoder.Encode(key, modifiers, _connectedKind == TransportKind.Ssh, NewLine, Document.ApplicationCursorKeys);
        if (bytes is null) return false;
        if (bytes.Length > 0 && Session.IsConnected) await Session.SendAsync(bytes);
        return true;
    }

    /// <summary>
    /// The view reports how many columns and rows of characters fit on the screen. The full-screen grid follows it, and the
    /// device is told so programs such as raspi-config or vim lay themselves out to fit.
    /// </summary>
    public async Task ResizeScreenAsync(int columns, int rows)
    {
        if (columns < 10 || rows < 2) return;
        if (_screenSize == (columns, rows)) return;
        _screenSize = (columns, rows);
        Document.Resize(columns, rows);
        await Session.ResizeAsync(Document.ScreenColumns, Document.ScreenRows);
    }

    /// <summary>Sends typed text (from the keyboard or an input method).</summary>
    public Task SendTextAsync(string text) =>
        text.Length > 0 && Session.IsConnected ? Session.SendAsync(Encoding.UTF8.GetBytes(text)) : Task.CompletedTask;

    /// <summary>Sends pasted text in one piece; each line break becomes what Enter sends.</summary>
    public Task PasteAsync(string text)
    {
        if (text.Length == 0 || !Session.IsConnected) return Task.CompletedTask;

        var enter = KeyEncoder.EnterBytes(_connectedKind == TransportKind.Ssh, NewLine);
        var bytes = new List<byte>();
        foreach (var line in text.Replace("\r\n", "\n").Replace('\r', '\n').Split('\n').Select((part, i) => (part, i)))
        {
            if (line.i > 0) bytes.AddRange(enter);
            bytes.AddRange(Encoding.UTF8.GetBytes(line.part));
        }

        return Session.SendAsync([.. bytes]);
    }

    /// <summary>Everything on the screen as plain text (for copying).</summary>
    public string ScreenText() => string.Join(Environment.NewLine, Document.Lines.Select(l => l.Text));

    // What the device sent, exactly as it came; the decoder rejoins a character cut between two packets.
    private void OnData(byte[] data)
    {
        var chars = new char[Encoding.UTF8.GetMaxCharCount(data.Length)];
        var count = _decoder.GetChars(data, 0, data.Length, chars, 0);
        if (count > 0) Document.Append(RowDirection.Rx, new string(chars, 0, count));
    }

    private void OnRow(TerminalRow row)
    {
        if (row.Direction == RowDirection.Info)
            Document.Append(RowDirection.Info, Translator.Instance.Get(row.Text));
    }

    private void OnSessionChanged(string? property)
    {
        OnPropertyChanged(nameof(StatusText));
        OnPropertyChanged(nameof(HasError));
        Document.CursorVisible = Session.IsConnected;
        if (property is nameof(TransportSession.State) or nameof(TransportSession.IsConnected) or null or "")
        {
            ConnectCommand.NotifyCanExecuteChanged();
            DisconnectCommand.NotifyCanExecuteChanged();
        }
    }

    private void Edit(Func<TerminalSettings, TerminalSettings> change) =>
        _settings.Update(_settings.Current with { Terminals = change(_settings.Current.Terminals) });

    public ValueTask DisposeAsync()
    {
        Translator.Instance.LanguageChanged -= _languageChanged;
        return Session.DisposeAsync();
    }
}
