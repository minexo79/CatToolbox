using CatToolBox.App.ViewModels.Terminals;
using CatToolBox.Core.Terminals;

namespace CatToolBox.App.Tests.Terminals;

public sealed class TransportSettingsViewModelTests
{
    private readonly FakeSettings _settings = new();
    private readonly FakePorts _ports = new("COM1");

    private TransportSettingsViewModel Create(bool allowSsh, TransportKind initial, Action<TransportKind>? changed = null) =>
        new(_settings, _ports, allowSsh, initial, changed ?? (_ => { }));

    [Fact]
    public void Options_follow_the_selected_kind()
    {
        var sut = Create(true, TransportKind.Serial);
        sut.TcpHost = "10.0.0.5";
        sut.TcpPort = 2323;
        sut.UdpLocalPort = 5000;
        sut.SshUser = "pi";

        sut.Kind = TransportKind.Tcp;
        Assert.Equal(new TcpOptions("10.0.0.5", 2323), sut.Options);
        sut.Kind = TransportKind.Udp;
        Assert.Equal(5000, Assert.IsType<UdpOptions>(sut.Options).LocalPort);
        sut.Kind = TransportKind.Ssh;
        Assert.Equal("pi", Assert.IsType<SshOptions>(sut.Options).User);
    }

    [Fact]
    public void Kinds_include_ssh_only_when_allowed()
    {
        Assert.DoesNotContain(TransportKind.Ssh, Create(false, TransportKind.Serial).Kinds.Select(k => k.Value));
        Assert.Contains(TransportKind.Ssh, Create(true, TransportKind.Serial).Kinds.Select(k => k.Value));
    }

    [Fact]
    public void A_remembered_ssh_kind_is_not_used_where_ssh_is_not_allowed() =>
        Assert.Equal(TransportKind.Serial, Create(false, TransportKind.Ssh).Kind);

    [Fact]
    public void Changing_the_kind_tells_the_page()
    {
        TransportKind? seen = null;
        Create(true, TransportKind.Serial, k => seen = k).Kind = TransportKind.Ssh;
        Assert.Equal(TransportKind.Ssh, seen);
    }

    [Fact]
    public void Visibility_flags_follow_the_kind()
    {
        var sut = Create(true, TransportKind.Serial);
        Assert.True(sut.IsSerial);
        sut.Kind = TransportKind.Ssh;
        Assert.True(sut.IsSsh);
        Assert.False(sut.IsSerial);
    }

    [Fact]
    public void Every_field_is_saved_at_once()
    {
        var sut = Create(true, TransportKind.Serial);
        sut.PortName = "COM7";
        sut.DataBits = 7;
        sut.Parity = SerialParity.Even;
        sut.StopBits = SerialStopBits.Two;
        sut.Flow = SerialFlow.RtsCts;
        sut.SshHost = "pi.local";
        sut.SshPort = 2222;
        sut.SshAuthMode = SshAuth.KeyFile;
        sut.SshKeyFile = @"C:\keys\id";
        sut.UdpRemoteHost = "10.0.0.9";
        sut.UdpRemotePort = 7000;

        var t = _settings.Current.Terminals;
        Assert.Equal(new SerialOptions("COM7", 115200, 7, SerialParity.Even, SerialStopBits.Two, SerialFlow.RtsCts), t.Serial);
        Assert.Equal(new SshOptions("pi.local", 2222, "", SshAuth.KeyFile, @"C:\keys\id"), t.Ssh);
        Assert.Equal(new UdpOptions(0, "10.0.0.9", 7000), t.Udp);
    }

    [Fact]
    public void Values_are_read_back_from_the_settings()
    {
        _settings.Update(_settings.Current with { Terminals = _settings.Current.Terminals with { Tcp = new TcpOptions("h", 99) } });
        var sut = Create(false, TransportKind.Tcp);
        Assert.Equal("h", sut.TcpHost);
        Assert.Equal(99, sut.TcpPort);
    }

    [Fact]
    public void Ports_are_listed_on_creation() => Assert.Equal(new[] { "COM1" }, Create(false, TransportKind.Serial).Ports);
}
