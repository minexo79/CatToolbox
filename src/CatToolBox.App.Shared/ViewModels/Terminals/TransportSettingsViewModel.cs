using System.Collections.ObjectModel;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using CatToolBox.App.Messages;
using CatToolBox.Core.Abstractions;
using CatToolBox.Core.Terminals;

namespace CatToolBox.App.ViewModels.Terminals;

/// <summary>
/// "Pick a transport and fill in its settings", shared by the serial monitor and the text console.
/// It keeps no copy of the values: each property reads from <see cref="ISettingsService"/> and writes straight back
/// (there is no Save button), so what was typed last time is there next time.
/// </summary>
public sealed partial class TransportSettingsViewModel : ObservableObject
{
    private readonly ISettingsService _settings;
    private readonly ISerialPortCatalog _catalog;
    private readonly Action<TransportKind> _kindChanged;

    public TransportSettingsViewModel(ISettingsService settings, ISerialPortCatalog catalog, bool allowSsh, TransportKind initial, Action<TransportKind> kindChanged)
    {
        _settings = settings;
        _catalog = catalog;
        _kindChanged = kindChanged;
        Kinds = allowSsh ? Choices.ConsoleKinds : Choices.MonitorKinds;
        _kind = Kinds.Any(k => k.Value == initial) ? initial : TransportKind.Serial;
        settings.Changed += (_, _) => OnPropertyChanged(string.Empty);
        RefreshPorts();
    }

    public IReadOnlyList<Option<TransportKind>> Kinds { get; }

    public static IReadOnlyList<Option<NewLineMode>> NewLines => Choices.NewLines;
    public static IReadOnlyList<Option<SerialParity>> Parities => Choices.Parities;
    public static IReadOnlyList<Option<SerialStopBits>> StopBitChoices => Choices.StopBitChoices;
    public static IReadOnlyList<Option<SerialFlow>> FlowControls => Choices.FlowControls;
    public static IReadOnlyList<Option<SshAuth>> SshAuths => Choices.SshAuths;
    public static IReadOnlyList<int> BaudRates { get; } = [1200, 2400, 4800, 9600, 19200, 38400, 57600, 115200, 230400, 460800, 921600];
    public static IReadOnlyList<int> DataBitChoices { get; } = [5, 6, 7, 8];

    public ObservableCollection<string> Ports { get; } = [];

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(IsSerial), nameof(IsTcp), nameof(IsUdp), nameof(IsSsh), nameof(IsNotSsh), nameof(Options))]
    private TransportKind _kind;

    partial void OnKindChanged(TransportKind value) => _kindChanged(value);

    public bool IsSerial => Kind == TransportKind.Serial;
    public bool IsTcp => Kind == TransportKind.Tcp;
    public bool IsUdp => Kind == TransportKind.Udp;
    public bool IsSsh => Kind == TransportKind.Ssh;
    public bool IsNotSsh => Kind != TransportKind.Ssh;

    /// <summary>What the form describes for the selected transport.</summary>
    public TransportOptions Options => Kind switch
    {
        TransportKind.Tcp => T.Tcp,
        TransportKind.Udp => T.Udp,
        TransportKind.Ssh => T.Ssh,
        _ => T.Serial,
    };

    // Serial
    public string PortName { get => T.Serial.PortName; set => Edit(t => t with { Serial = t.Serial with { PortName = value ?? "" } }); }
    public int BaudRate { get => T.Serial.BaudRate; set => Edit(t => t with { Serial = t.Serial with { BaudRate = value } }); }
    public int DataBits { get => T.Serial.DataBits; set => Edit(t => t with { Serial = t.Serial with { DataBits = value } }); }
    public SerialParity Parity { get => T.Serial.Parity; set => Edit(t => t with { Serial = t.Serial with { Parity = value } }); }
    public SerialStopBits StopBits { get => T.Serial.StopBits; set => Edit(t => t with { Serial = t.Serial with { StopBits = value } }); }
    public SerialFlow Flow { get => T.Serial.Flow; set => Edit(t => t with { Serial = t.Serial with { Flow = value } }); }

    // TCP
    public string TcpHost { get => T.Tcp.Host; set => Edit(t => t with { Tcp = t.Tcp with { Host = value ?? "" } }); }
    public int TcpPort { get => T.Tcp.Port; set => Edit(t => t with { Tcp = t.Tcp with { Port = value } }); }

    // UDP
    public int UdpLocalPort { get => T.Udp.LocalPort; set => Edit(t => t with { Udp = t.Udp with { LocalPort = value } }); }
    public string UdpRemoteHost { get => T.Udp.RemoteHost; set => Edit(t => t with { Udp = t.Udp with { RemoteHost = value ?? "" } }); }
    public int UdpRemotePort { get => T.Udp.RemotePort; set => Edit(t => t with { Udp = t.Udp with { RemotePort = value } }); }

    // SSH (the password and key passphrase are never here; see TextConsoleViewModel)
    public string SshHost { get => T.Ssh.Host; set => Edit(t => t with { Ssh = t.Ssh with { Host = value ?? "" } }); }
    public int SshPort { get => T.Ssh.Port; set => Edit(t => t with { Ssh = t.Ssh with { Port = value } }); }
    public string SshUser { get => T.Ssh.User; set => Edit(t => t with { Ssh = t.Ssh with { User = value ?? "" } }); }
    public SshAuth SshAuthMode { get => T.Ssh.Auth; set => Edit(t => t with { Ssh = t.Ssh with { Auth = value } }); }
    public string SshKeyFile { get => T.Ssh.KeyFilePath; set => Edit(t => t with { Ssh = t.Ssh with { KeyFilePath = value ?? "" } }); }

    public bool IsSshKey => IsSsh && T.Ssh.Auth == SshAuth.KeyFile;
    public bool IsSshPassword => IsSsh && T.Ssh.Auth == SshAuth.Password;

    [RelayCommand]
    private void RefreshPorts()
    {
        Ports.Clear();
        foreach (var port in _catalog.ListPorts())
            Ports.Add(port);
    }

    private TerminalSettings T => _settings.Current.Terminals;

    private void Edit(Func<TerminalSettings, TerminalSettings> change)
    {
        _settings.Update(_settings.Current with { Terminals = change(T) });
        OnPropertyChanged(string.Empty); // Update() may have clamped the value; show what was kept
    }
}
