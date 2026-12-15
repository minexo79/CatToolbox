using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using CatToolBox.App.Localization;
using CatToolBox.App.Services;
using CatToolBox.App.Terminals;
using CatToolBox.Core.Abstractions;
using CatToolBox.Core.Terminals;
using System.Text;

namespace CatToolBox.App.ViewModels.Terminals;

/// <summary>
/// The text console page: type a command, read the answer, over Serial, TCP, UDP or SSH.
/// It shows what the device sends (colours included) and does not echo; Enter sends the line plus the chosen line ending.
///
/// SSH secrets: the password / key passphrase typed here live only in memory. They are stored (encrypted, by
/// <see cref="ISshSecretStore"/>) only while "remember" is on, and never in settings.json or the log.
/// </summary>
public sealed partial class TextConsoleViewModel : ObservableObject, IPageStatus, IAsyncDisposable
{
    private const int MaxHistory = 200;

    private readonly ISettingsService _settings;
    private readonly ISshSecretStore _secrets;
    private readonly List<string> _history = [];
    private int _historyIndex;   // == _history.Count while the user is typing a new line

    public TextConsoleViewModel(TransportSession session, ISettingsService settings, ISerialPortCatalog catalog, ISshSecretStore secrets, IUiDispatcher ui)
    {
        Session = session;
        _settings = settings;
        _secrets = secrets;
        Settings = new TransportSettingsViewModel(settings, catalog, allowSsh: true, settings.Current.Terminals.ConsoleKind,
            kind => Edit(t => t with { ConsoleKind = kind }));
        Document.MaxLines = settings.Current.Terminals.BufferLines;
        session.MaxRows = settings.Current.Terminals.BufferLines;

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

    [ObservableProperty] private string _inputText = "";

    /// <summary>The SSH password; memory only.</summary>
    [ObservableProperty] private string _password = "";

    /// <summary>The passphrase of the key file; memory only.</summary>
    [ObservableProperty] private string _passphrase = "";

    public int HistoryCount => _history.Count;

    public bool RememberPassword
    {
        get => _settings.Current.Terminals.RememberSshPassword;
        set
        {
            Edit(t => t with { RememberSshPassword = value });
            if (!value) ForgetSecret();
        }
    }

    public NewLineMode NewLine
    {
        get => _settings.Current.Terminals.NewLine;
        set => Edit(t => t with { NewLine = value });
    }

    public string StatusText => TerminalStatus.Text(Session);

    public bool HasError => TerminalStatus.HasError(Session);

    private bool CanConnect() => Session.State is TransportState.Disconnected or TransportState.Failed;

    private bool CanDisconnect() => Session.State is TransportState.Connected or TransportState.Connecting;

    private bool CanSend() => Session.IsConnected;

    [RelayCommand(CanExecute = nameof(CanConnect))]
    private async Task ConnectAsync()
    {
        SshCredentials? credentials = null;
        if (Settings.Kind == TransportKind.Ssh)
        {
            credentials = new SshCredentials(Password, Passphrase);
            if (RememberPassword) RememberSecret();
        }

        await Session.ConnectAsync(Settings.Options, credentials);
    }

    [RelayCommand(CanExecute = nameof(CanDisconnect))]
    private Task DisconnectAsync() => Session.DisconnectAsync();

    [RelayCommand(CanExecute = nameof(CanSend))]
    private async Task SubmitAsync()
    {
        var line = InputText;
        if (line.Length > 0 && (_history.Count == 0 || _history[^1] != line))
        {
            _history.Add(line);
            if (_history.Count > MaxHistory) _history.RemoveAt(0);
            OnPropertyChanged(nameof(HistoryCount));
        }

        _historyIndex = _history.Count;
        InputText = "";
        await Session.SendAsync([.. Encoding.UTF8.GetBytes(line), .. NewLine.Bytes()]);
    }

    /// <summary>Ctrl+C: the interrupt character (0x03), not a copy.</summary>
    [RelayCommand(CanExecute = nameof(CanSend))]
    private Task SendCtrlCAsync() => Session.SendAsync([0x03]);

    [RelayCommand]
    private void HistoryUp()
    {
        if (_history.Count == 0) return;
        _historyIndex = Math.Max(0, _historyIndex - 1);
        InputText = _history[_historyIndex];
    }

    [RelayCommand]
    private void HistoryDown()
    {
        if (_history.Count == 0 || _historyIndex >= _history.Count) return;
        _historyIndex++;
        InputText = _historyIndex < _history.Count ? _history[_historyIndex] : "";
    }

    [RelayCommand]
    private void Clear()
    {
        Session.Clear();
        Document.Clear();
    }

    private void OnRow(TerminalRow row)
    {
        switch (row.Direction)
        {
            case RowDirection.Rx:
                Document.Append(RowDirection.Rx, row.Partial ? row.Text : row.Text + "\n");
                break;
            case RowDirection.Info:
                Document.Append(RowDirection.Info, Translator.Instance.Get(row.Text));
                break;
        }
    }

    private void OnSessionChanged(string? property)
    {
        OnPropertyChanged(nameof(StatusText));
        OnPropertyChanged(nameof(HasError));
        if (property is nameof(TransportSession.State) or nameof(TransportSession.IsConnected) or null or "")
        {
            ConnectCommand.NotifyCanExecuteChanged();
            DisconnectCommand.NotifyCanExecuteChanged();
            SubmitCommand.NotifyCanExecuteChanged();
            SendCtrlCCommand.NotifyCanExecuteChanged();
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
