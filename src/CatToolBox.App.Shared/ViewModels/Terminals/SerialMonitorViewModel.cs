using System.ComponentModel;
using System.Globalization;
using System.Text;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using CatToolBox.App.Localization;
using CatToolBox.App.Services;
using CatToolBox.App.Terminals;
using CatToolBox.Core.Abstractions;
using CatToolBox.Core.Terminals;

namespace CatToolBox.App.ViewModels.Terminals;

/// <summary>
/// The serial monitor page: watch data arrive over Serial, TCP or UDP and send some back.
/// The connection and rows live in the <see cref="TransportSession"/>, so leaving the page does not disconnect.
/// Hex view, time stamps and the filter only change how rows are shown, never what is saved.
/// </summary>
public sealed partial class SerialMonitorViewModel : ObservableObject, IPageStatus, IAsyncDisposable
{
    private readonly ISettingsService _settings;
    private readonly FilteredCollection<TerminalRow> _visible;
    private readonly EventHandler _languageChanged;

    public SerialMonitorViewModel(TransportSession session, ISettingsService settings, ISerialPortCatalog catalog, IUiDispatcher ui, IPredefinedCommandStore commands)
    {
        Session = session;
        Predefined = new PredefinedCommandsViewModel(commands, c => SendDataAsync(c.Data, c.Hex), c => (SendText, SendAsHex) = (c.Data, c.Hex));
        _settings = settings;
        Settings = new TransportSettingsViewModel(settings, catalog, allowSsh: false, settings.Current.Terminals.MonitorKind,
            kind => Edit(t => t with { MonitorKind = kind }));
        session.MaxRows = settings.Current.Terminals.BufferLines;
        session.RowPerPacket = true;

        _visible = new FilteredCollection<TerminalRow>(session.Rows, Matches);
        session.PropertyChanged += (_, e) => ui.Post(() => OnSessionChanged(e.PropertyName));
        settings.Changed += (_, _) => ui.Post(() => OnPropertyChanged(string.Empty));
        _languageChanged = (_, _) => ui.Post(() => { OnPropertyChanged(nameof(StatusText)); OnPropertyChanged(nameof(SendErrorText)); BumpFormat(); });
        Translator.Instance.LanguageChanged += _languageChanged;
    }

    public TransportSession Session { get; }

    public TransportSettingsViewModel Settings { get; }

    public PredefinedCommandsViewModel Predefined { get; }

    /// <summary>The rows the filter lets through, oldest first.</summary>
    public FilteredCollection<TerminalRow> VisibleRows => _visible;

    /// <summary>Changes whenever how a row is written changes, so the list redraws its text.</summary>
    [ObservableProperty] private int _formatVersion;

    /// <summary>Set by the view: returns where to save, or null when the user cancelled.</summary>
    public Func<Task<string?>> PickSavePath { get; set; } = () => Task.FromResult<string?>(null);

    [ObservableProperty] private string _filterText = "";
    [ObservableProperty] private string _sendText = "";
    [ObservableProperty] private bool _sendAsHex;
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(SendErrorText))]
    private string? _sendError;

    /// <summary>The send error in the current language, or null.</summary>
    public string? SendErrorText => SendError is null ? null : Translator.Instance.Get(SendError);

    partial void OnFilterTextChanged(string value) => _visible.Refresh();

    public bool HexView
    {
        get => _settings.Current.Terminals.HexView;
        set { Edit(t => t with { HexView = value }); BumpFormat(); }
    }

    public bool ShowTimestamp
    {
        get => _settings.Current.Terminals.ShowTimestamp;
        set { Edit(t => t with { ShowTimestamp = value }); BumpFormat(); }
    }

    public bool AutoScroll
    {
        get => _settings.Current.Terminals.AutoScroll;
        set => Edit(t => t with { AutoScroll = value });
    }

    /// <summary>Text size, set on the Settings page.</summary>
    public int FontSize => _settings.Current.Terminals.MonitorFontSize;

    public NewLineMode NewLine
    {
        get => _settings.Current.Terminals.NewLine;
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

    private bool CanConnect() => Session.State is TransportState.Disconnected or TransportState.Failed;

    private bool CanDisconnect() => Session.State is TransportState.Connected or TransportState.Connecting;

    private bool CanSend() => Session.IsConnected;

    [RelayCommand(CanExecute = nameof(CanConnect))]
    private Task ConnectAsync() => Session.ConnectAsync(Settings.Options, null);

    [RelayCommand(CanExecute = nameof(CanDisconnect))]
    private Task DisconnectAsync() => Session.DisconnectAsync();

    [RelayCommand(CanExecute = nameof(CanSend))]
    private Task SendAsync() => SendDataAsync(SendText, SendAsHex);

    private async Task SendDataAsync(string text, bool hex)
    {
        if (!Session.IsConnected)
        {
            SendError = "Terminal.Error.NotConnected";
            return;
        }

        byte[] data;
        if (hex)
        {
            if (!HexFormatter.TryParse(text, out data))
            {
                SendError = "Terminal.Error.HexInvalid";
                return;
            }
        }
        else
        {
            data = [.. Encoding.UTF8.GetBytes(text), .. NewLine.Bytes()];
        }

        SendError = null;
        await Session.SendAsync(data);
    }

    [RelayCommand]
    private void Clear() => Session.Clear();

    [RelayCommand]
    private async Task SaveAsync()
    {
        if (await PickSavePath() is not { Length: > 0 } path) return;
        await Session.SaveAsync(path, Format);
    }

    /// <summary>One row as shown and saved, the way xTools writes it: <c>[Rx 09:54:37] 10 C6 50</c>.</summary>
    public string Format(TerminalRow row)
    {
        var (_, label, time, body) = Parts(row);
        return $"[{label}{time}] {body}".TrimEnd();
    }

    /// <summary>The pieces of a row, so the list can colour the direction and the time.</summary>
    public RowParts Parts(TerminalRow row)
    {
        var label = row.Direction switch { RowDirection.Rx => "Rx", RowDirection.Tx => "Tx", _ => "--" };
        var time = ShowTimestamp ? " " + row.Time.ToString("HH:mm:ss", CultureInfo.InvariantCulture) : "";
        var body = row.Direction == RowDirection.Info ? Translator.Instance.Get(row.Text)
            : HexView ? string.Join(' ', row.Raw.Select(b => b.ToString("X2", CultureInfo.InvariantCulture)))
            : row.Text.TrimEnd('\r', '\n');
        return new RowParts(row.Direction, label, time, body);
    }

    private bool Matches(TerminalRow row) => LogFilter.Matches(Format(row), FilterText);

    private void OnSessionChanged(string? property)
    {
        OnPropertyChanged(nameof(StatusText));
        OnPropertyChanged(nameof(HasError));
        if (property is nameof(TransportSession.State) or nameof(TransportSession.IsConnected) or null or "")
        {
            ConnectCommand.NotifyCanExecuteChanged();
            DisconnectCommand.NotifyCanExecuteChanged();
            SendCommand.NotifyCanExecuteChanged();
        }
    }

    private void BumpFormat()
    {
        FormatVersion++;
        _visible.Refresh();
    }

    private void Edit(Func<TerminalSettings, TerminalSettings> change) =>
        _settings.Update(_settings.Current with { Terminals = change(_settings.Current.Terminals) });

    public ValueTask DisposeAsync()
    {
        Translator.Instance.LanguageChanged -= _languageChanged;
        Predefined.Dispose();
        return Session.DisposeAsync();
    }
}
