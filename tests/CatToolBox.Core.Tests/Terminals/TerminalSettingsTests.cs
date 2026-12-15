using System.Text.Json;
using CatToolBox.Core.Abstractions;
using CatToolBox.Core.Terminals;

namespace CatToolBox.Core.Tests.Terminals;

public sealed class TerminalSettingsTests
{
    [Fact]
    public void Defaults_match_the_design()
    {
        var s = new TerminalSettings();
        Assert.Equal(TransportKind.Serial, s.MonitorKind);
        Assert.Equal(TransportKind.Serial, s.ConsoleKind);
        Assert.True(s.ShowTimestamp);
        Assert.True(s.AutoScroll);
        Assert.False(s.HexView);
        Assert.Equal(NewLineMode.CrLf, s.NewLine);
        Assert.Equal(10_000, s.BufferLines);
        Assert.False(s.RememberSshPassword);
        Assert.Equal(115200, s.Serial.BaudRate);
        Assert.Equal(22, s.Ssh.Port);
    }

    [Fact]
    public void Buffer_lines_are_clamped() => Assert.Equal(1_000, (new TerminalSettings { BufferLines = 5 }).Normalize().BufferLines);

    [Fact]
    public void Tcp_port_zero_becomes_one() =>
        Assert.Equal(1, (new TerminalSettings { Tcp = new TcpOptions(Port: 0) }).Normalize().Tcp.Port);

    [Fact]
    public void Ports_and_terminal_size_are_clamped()
    {
        var s = new TerminalSettings
        {
            Udp = new UdpOptions(LocalPort: 70_000, RemotePort: -3),
            Ssh = new SshOptions(Port: 0, Columns: 5, Rows: 999),
        }.Normalize();
        Assert.Equal(65_535, s.Udp.LocalPort);
        Assert.Equal(0, s.Udp.RemotePort);
        Assert.Equal(1, s.Ssh.Port);
        Assert.Equal(20, s.Ssh.Columns);
        Assert.Equal(200, s.Ssh.Rows);
    }

    [Fact]
    public void Undefined_enum_values_fall_back_to_defaults()
    {
        var s = new TerminalSettings { NewLine = (NewLineMode)99, MonitorKind = (TransportKind)42 }.Normalize();
        Assert.Equal(NewLineMode.CrLf, s.NewLine);
        Assert.Equal(TransportKind.Serial, s.MonitorKind);
    }

    [Theory]
    [InlineData(NewLineMode.None, new byte[0])]
    [InlineData(NewLineMode.Cr, new byte[] { 13 })]
    [InlineData(NewLineMode.Lf, new byte[] { 10 })]
    [InlineData(NewLineMode.CrLf, new byte[] { 13, 10 })]
    public void NewLine_bytes(NewLineMode mode, byte[] expected) => Assert.Equal(expected, mode.Bytes());

    [Fact]
    public void App_settings_round_trip_keeps_terminals_and_normalize_reaches_it()
    {
        var s = new AppSettings
        {
            Terminals = new TerminalSettings
            {
                Serial = new SerialOptions("COM3", 9600, 7, SerialParity.Even, SerialStopBits.Two, SerialFlow.RtsCts),
                Ssh = new SshOptions("pi.local", 2222, "pi"),
                HexView = true,
                NewLine = NewLineMode.Lf,
            },
        };
        var back = JsonSerializer.Deserialize<AppSettings>(JsonSerializer.Serialize(s));
        Assert.Equivalent(s.Terminals, back!.Terminals);
        Assert.Equal(1_000, (new AppSettings { Terminals = new TerminalSettings { BufferLines = 1 } }).Normalize().Terminals.BufferLines);
    }

    [Theory]
    [InlineData(TransportKind.Tcp)]
    [InlineData(TransportKind.Udp)]
    public void Console_kind_other_than_serial_or_ssh_becomes_serial(TransportKind kind) =>
        Assert.Equal(TransportKind.Serial, (new TerminalSettings { ConsoleKind = kind }).Normalize().ConsoleKind);
}
