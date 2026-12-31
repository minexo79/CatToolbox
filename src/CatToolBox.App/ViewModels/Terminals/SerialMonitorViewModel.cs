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
public sealed partial class SerialMonitorViewModel : TerminalPageViewModel
{
    private readonly ListCollectionView _visible;

    public SerialMonitorViewModel(TransportSession session, ISettingsService settings, ISerialPortCatalog catalog, IUiDispatcher ui, IPredefinedCommandStore commands)
        : base(session, settings, catalog, ui, allowSsh: false, settings.Current.Terminals.MonitorKind, (t, kind) => t with { MonitorKind = kind })
    {
        Predefined = new PredefinedCommandsViewModel(commands, c => SendDataAsync(c.Data, c.Hex), c => (SendText, SendAsHex) = (c.Data, c.Hex));
        session.RowPerPacket = true;
        _visible = new ListCollectionView(session.Rows) { Filter = Matches };
    }

    public PredefinedCommandsViewModel Predefined { get; }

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
        get => Terminals.HexView;
        set { Edit(t => t with { HexView = value }); BumpFormat(); }
    }

    public bool ShowTimestamp
    {
        get => Terminals.ShowTimestamp;
        set { Edit(t => t with { ShowTimestamp = value }); BumpFormat(); }
    }

    public bool AutoScroll
    {
        get => Terminals.AutoScroll;
        set => Edit(t => t with { AutoScroll = value });
    }

    /// <summary>Text size, set on the Settings page.</summary>
    public int FontSize => Terminals.MonitorFontSize;

    private bool CanSend() => Session.IsConnected;

    [RelayCommand(CanExecute = nameof(CanConnect))]
    private Task ConnectAsync() => Session.ConnectAsync(Settings.Options, null);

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
        if (PickSavePath() is not { Length: > 0 } path) return;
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

    private bool Matches(object item) => item is TerminalRow row && LogFilter.Matches(Format(row), FilterText);

    private void BumpFormat()
    {
        FormatVersion++;
        _visible.Refresh();
    }

    protected override void NotifyStateCommands()
    {
        ConnectCommand.NotifyCanExecuteChanged();
        SendCommand.NotifyCanExecuteChanged();
    }

    protected override void OnLanguageChanged()
    {
        base.OnLanguageChanged();
        OnPropertyChanged(nameof(SendErrorText));
        BumpFormat();
    }

    public override ValueTask DisposeAsync()
    {
        Predefined.Dispose();
        return base.DisposeAsync();
    }
}
