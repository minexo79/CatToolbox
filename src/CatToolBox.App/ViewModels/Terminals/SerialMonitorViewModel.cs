using System.ComponentModel;
using System.Globalization;
using System.Text;
using System.Windows.Data;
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
    private readonly ListCollectionView _visible;

    public SerialMonitorViewModel(TransportSession session, ISettingsService settings, ISerialPortCatalog catalog, IUiDispatcher ui)
    {
        Session = session;
        _settings = settings;
        Settings = new TransportSettingsViewModel(settings, catalog, allowSsh: false, settings.Current.Terminals.MonitorKind,
            kind => Edit(t => t with { MonitorKind = kind }));
        session.MaxRows = settings.Current.Terminals.BufferLines;

        _visible = new ListCollectionView(session.Rows) { Filter = Matches };
        session.PropertyChanged += (_, e) => ui.Post(() => OnSessionChanged(e.PropertyName));
        settings.Changed += (_, _) => ui.Post(() => OnPropertyChanged(string.Empty));
        Translator.Instance.LanguageChanged += (_, _) => ui.Post(() => { OnPropertyChanged(nameof(StatusText)); OnPropertyChanged(nameof(SendErrorText)); BumpFormat(); });
    }

    public TransportSession Session { get; }

    public TransportSettingsViewModel Settings { get; }

    /// <summary>The rows the filter lets through, oldest first.</summary>
    public ICollectionView VisibleRows => _visible;

    /// <summary>Changes whenever how a row is written changes, so the list redraws its text.</summary>
    [ObservableProperty] private int _formatVersion;

    /// <summary>Set by the view: returns where to save, or null when the user cancelled.</summary>
    public Func<string?> PickSavePath { get; set; } = () => null;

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

    public NewLineMode NewLine
    {
        get => _settings.Current.Terminals.NewLine;
        set => Edit(t => t with { NewLine = value });
    }

    public string StatusText
    {
        get
        {
            var translator = Translator.Instance;
            var state = translator.Get($"Terminal.Status.{Session.State}");
            var text = Session.ErrorKey is { } key ? $"{state} — {translator.Get(key)}" : state;
            return $"{text}    {translator.Get("Terminal.Status.Bytes", Session.RxBytes, Session.TxBytes)}";
        }
    }

    public bool HasError => Session.ErrorKey is not null && Session.State == TransportState.Failed;

    private bool CanConnect() => Session.State is TransportState.Disconnected or TransportState.Failed;

    private bool CanDisconnect() => Session.State is TransportState.Connected or TransportState.Connecting;

    private bool CanSend() => Session.IsConnected;

    [RelayCommand(CanExecute = nameof(CanConnect))]
    private Task ConnectAsync() => Session.ConnectAsync(Settings.Options, null);

    [RelayCommand(CanExecute = nameof(CanDisconnect))]
    private Task DisconnectAsync() => Session.DisconnectAsync();

    [RelayCommand(CanExecute = nameof(CanSend))]
    private async Task SendAsync()
    {
        byte[] data;
        if (SendAsHex)
        {
            if (!HexFormatter.TryParse(SendText, out data))
            {
                SendError = "Terminal.Error.HexInvalid";
                return;
            }
        }
        else
        {
            data = [.. Encoding.UTF8.GetBytes(SendText), .. NewLine.Bytes()];
        }

        SendError = null;
        await Session.SendAsync(data);
    }

    [RelayCommand]
    private void Clear() => Session.Clear();

    [RelayCommand]
    private async Task SaveAsync()
    {
        if (PickSavePath() is not { Length: > 0 } path) return;
        await Session.SaveAsync(path, Format);
    }

    /// <summary>One row as shown and saved: [time] RX/TX/INFO then the text, or a hex dump in hex view.</summary>
    public string Format(TerminalRow row)
    {
        var prefix = new StringBuilder();
        if (ShowTimestamp) prefix.Append(row.Time.ToString("HH:mm:ss.fff", CultureInfo.InvariantCulture)).Append("  ");
        prefix.Append(row.Direction switch { RowDirection.Rx => "RX", RowDirection.Tx => "TX", _ => "--" }).Append("  ");

        if (row.Direction == RowDirection.Info)
            return prefix + Translator.Instance.Get(row.Text);
        if (!HexView)
            return prefix + row.Text;

        var dump = HexFormatter.Dump(row.Raw).ToList();
        var indent = new string(' ', prefix.Length);
        return dump.Count == 0 ? prefix.ToString().TrimEnd() : prefix + string.Join(Environment.NewLine + indent, dump);
    }

    private bool Matches(object item) => item is TerminalRow row && LogFilter.Matches(Format(row), FilterText);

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

    public ValueTask DisposeAsync() => Session.DisposeAsync();
}
