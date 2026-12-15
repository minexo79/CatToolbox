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
/// SSH secrets: the password / key passphrase typed here live only in memory. They are stored (encrypted, by
/// <see cref="ISshSecretStore"/>) only while "remember" is on, and never in settings.json or the log.
/// </summary>
public sealed partial class TextConsoleViewModel : ObservableObject, IPageStatus, IAsyncDisposable
{
    private readonly ISettingsService _settings;
    private readonly ISshSecretStore _secrets;
    private readonly Decoder _decoder = new UTF8Encoding(false).GetDecoder();
    private TransportKind _connectedKind;

    public TextConsoleViewModel(TransportSession session, ISettingsService settings, ISerialPortCatalog catalog, ISshSecretStore secrets, IUiDispatcher ui)
    {
        Session = session;
        _settings = settings;
        _secrets = secrets;
        Settings = new TransportSettingsViewModel(settings, catalog, allowSsh: true, settings.Current.Terminals.ConsoleKind,
            kind => Edit(t => t with { ConsoleKind = kind }));
        _connectedKind = Settings.Kind;
        Document.MaxLines = settings.Current.Terminals.BufferLines;
        session.MaxRows = settings.Current.Terminals.BufferLines;

        session.Data += OnData;
        session.Chunk += OnRow;
        session.PropertyChanged += (_, e) => ui.Post(() => OnSessionChanged(e.PropertyName));
        Settings.PropertyChanged += (_, _) => Prefill();
        settings.Changed += (_, _) => ui.Post(() => OnPropertyChanged(string.Empty));
        Translator.Instance.LanguageChanged += (_, _) => ui.Post(() => OnPropertyChanged(nameof(StatusText)));
        Prefill();
    }

    public TransportSession Session { get; }

    public TransportSettingsViewModel Settings { get; }

    public ConsoleDocument Document { get; } = new();

    /// <summary>The SSH password; memory only.</summary>
    [ObservableProperty] private string _password = "";

    /// <summary>The passphrase of the key file; memory only.</summary>
    [ObservableProperty] private string _passphrase = "";

    public bool RememberPassword
    {
        get => _settings.Current.Terminals.RememberSshPassword;
        set
        {
            Edit(t => t with { RememberSshPassword = value });
            if (!value) ForgetSecret();
        }
    }

    /// <summary>The line ending Enter sends on serial, TCP and UDP links (an SSH shell always gets a carriage return).</summary>
    public NewLineMode NewLine
    {
        get => _settings.Current.Terminals.NewLine;
        set => Edit(t => t with { NewLine = value });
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
            credentials = new SshCredentials(Password, Passphrase);
            if (RememberPassword) RememberSecret();
        }

        _connectedKind = Settings.Kind;
        await Session.ConnectAsync(Settings.Options, credentials);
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
        var bytes = KeyEncoder.Encode(key, modifiers, _connectedKind == TransportKind.Ssh, NewLine);
        if (bytes is null) return false;
        if (bytes.Length > 0 && Session.IsConnected) await Session.SendAsync(bytes);
        return true;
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

    private SshOptions Ssh => _settings.Current.Terminals.Ssh;

    /// <summary>Fills in the remembered secret for the current host, port and user (only when "remember" is on and nothing is typed yet).</summary>
    private void Prefill()
    {
        if (!RememberPassword || Ssh.Host.Length == 0 || Ssh.User.Length == 0) return;
        var keyLogin = Ssh.Auth == SshAuth.KeyFile;
        if ((keyLogin ? Passphrase : Password).Length > 0) return;   // already typed: nothing to fill, and no need to decrypt anything
        if (_secrets.Get(Ssh.Host, Ssh.Port, Ssh.User) is not { } secret) return;

        if (keyLogin) Passphrase = secret;
        else Password = secret;
    }

    private void RememberSecret()
    {
        var secret = Ssh.Auth == SshAuth.KeyFile ? Passphrase : Password;
        if (secret.Length > 0) _secrets.Set(Ssh.Host, Ssh.Port, Ssh.User, secret);
    }

    private void ForgetSecret()
    {
        if (Ssh.Host.Length > 0 && Ssh.User.Length > 0) _secrets.Remove(Ssh.Host, Ssh.Port, Ssh.User);
    }

    private void Edit(Func<TerminalSettings, TerminalSettings> change) =>
        _settings.Update(_settings.Current with { Terminals = change(_settings.Current.Terminals) });

    public ValueTask DisposeAsync() => Session.DisposeAsync();
}
