using System.IO;
using System.Text;
using CatToolBox.App.Localization;
using CatToolBox.App.Terminals;
using CatToolBox.App.ViewModels.Terminals;
using CatToolBox.Core.Terminals;

namespace CatToolBox.App.Tests.Terminals;

[Collection("Translator")]
public sealed class SerialMonitorViewModelTests : IAsyncLifetime
{
    private readonly TerminalHarness _h = new();
    private readonly SerialMonitorViewModel _sut;

    public SerialMonitorViewModelTests()
    {
        Translator.Instance.UseLoader(Dictionaries);
        Translator.Instance.SetLanguage("en");
        _sut = _h.NewMonitor();
    }

    public Task InitializeAsync() => Task.CompletedTask;

    public async Task DisposeAsync()
    {
        await _sut.DisposeAsync();
        Translator.Instance.UseLoader(null);
    }

    private static IReadOnlyDictionary<string, string> Dictionaries(string language) => language == "en"
        ? new Dictionary<string, string>
        {
            ["Terminal.Status.Disconnected"] = "Disconnected", ["Terminal.Status.Connecting"] = "Connecting", ["Terminal.Status.Connected"] = "Connected",
            ["Terminal.Status.Failed"] = "Failed", ["Terminal.Status.Bytes"] = "RX {0:N0} B  TX {1:N0} B",
            ["Terminal.Error.DeviceLost"] = "Device lost", ["Terminal.Error.HexInvalid"] = "Not valid hex",
        }
        : new Dictionary<string, string>
        {
            ["Terminal.Status.Disconnected"] = "未連線", ["Terminal.Status.Connecting"] = "連線中", ["Terminal.Status.Connected"] = "已連線",
            ["Terminal.Status.Failed"] = "失敗", ["Terminal.Status.Bytes"] = "RX {0:N0} B  TX {1:N0} B",
            ["Terminal.Error.DeviceLost"] = "裝置已中斷", ["Terminal.Error.HexInvalid"] = "不是有效的十六進位",
        };

    private static byte[] B(string s) => Encoding.UTF8.GetBytes(s);

    private async Task<FakeTransport> ConnectAsync()
    {
        await _sut.ConnectCommand.ExecuteAsync(null);
        return _h.Factory.Last;
    }

    [Fact]
    public async Task Connect_uses_the_options_from_the_form()
    {
        _sut.Settings.PortName = "COM3";
        _sut.Settings.BaudRate = 9600;

        await ConnectAsync();

        var (options, credentials) = Assert.Single(_h.Factory.Requests);
        var serial = Assert.IsType<SerialOptions>(options);
        Assert.Equal("COM3", serial.PortName);
        Assert.Equal(9600, serial.BaudRate);
        Assert.Null(credentials);
    }

    [Fact]
    public void Changing_a_field_saves_it_to_settings_at_once()
    {
        _sut.Settings.BaudRate = 57600;
        Assert.Equal(57600, _h.Settings.Current.Terminals.Serial.BaudRate);

        _sut.HexView = true;
        Assert.True(_h.Settings.Current.Terminals.HexView);

        _sut.Settings.Kind = TransportKind.Tcp;
        Assert.Equal(TransportKind.Tcp, _h.Settings.Current.Terminals.MonitorKind);
    }

    [Fact]
    public void Monitor_offers_only_serial_tcp_udp() =>
        Assert.Equal(new[] { TransportKind.Serial, TransportKind.Tcp, TransportKind.Udp }, _sut.Settings.Kinds.Select(k => k.Value));

    [Fact]
    public async Task Filter_hides_non_matching_rows_but_History_keeps_them()
    {
        var t = await ConnectAsync();
        t.Raise(B("boot ok\nerror 7\nboot done\n"));
        _sut.Session.Flush();
        Assert.Equal(3, _sut.VisibleRows.Cast<TerminalRow>().Count());

        _sut.FilterText = "boot";

        Assert.Equal(2, _sut.VisibleRows.Cast<TerminalRow>().Count());
        Assert.Equal(3, _sut.Session.History.Count);
    }

    [Fact]
    public async Task Format_switches_between_text_and_hex_and_prefixes_time_and_direction()
    {
        var t = await ConnectAsync();
        t.Raise(B("AB\n"));
        _sut.Session.Flush();
        await _sut.Session.SendAsync(B("ok"));
        var rx = _sut.Session.Rows[0];
        var tx = _sut.Session.Rows[1];

        var text = _sut.Format(rx);
        Assert.Contains("RX", text);
        Assert.Contains("AB", text);
        Assert.Contains("12:00:00", text);
        Assert.Contains("TX", _sut.Format(tx));

        _sut.ShowTimestamp = false;
        Assert.DoesNotContain("12:00:00", _sut.Format(rx));

        _sut.HexView = true;
        Assert.Contains("41 42", _sut.Format(rx));
    }

    [Theory]
    [InlineData("4G")]
    [InlineData("414")]
    [InlineData("")]
    public async Task Send_as_hex_with_invalid_text_sets_SendError_and_sends_nothing(string text)
    {
        var t = await ConnectAsync();
        _sut.SendAsHex = true;
        _sut.SendText = text;

        await _sut.SendCommand.ExecuteAsync(null);

        Assert.Equal("Terminal.Error.HexInvalid", _sut.SendError);
        Assert.Empty(t.Sent);
    }

    [Fact]
    public async Task Send_as_hex_sends_the_bytes_without_a_line_ending_and_clears_the_error()
    {
        var t = await ConnectAsync();
        _sut.SendAsHex = true;
        _sut.SendText = "zz";
        await _sut.SendCommand.ExecuteAsync(null);
        Assert.NotNull(_sut.SendError);

        _sut.SendText = "41 42";
        await _sut.SendCommand.ExecuteAsync(null);

        Assert.Null(_sut.SendError);
        Assert.Equal(new byte[] { 0x41, 0x42 }, Assert.Single(t.Sent));
    }

    [Fact]
    public async Task Send_appends_the_selected_newline()
    {
        var t = await ConnectAsync();
        _sut.NewLine = NewLineMode.CrLf;
        _sut.SendText = "AT";

        await _sut.SendCommand.ExecuteAsync(null);

        Assert.Equal(new byte[] { 0x41, 0x54, 0x0D, 0x0A }, Assert.Single(t.Sent));
    }

    [Fact]
    public async Task Send_is_disabled_when_not_connected()
    {
        Assert.False(_sut.SendCommand.CanExecute(null));
        var t = await ConnectAsync();
        Assert.True(_sut.SendCommand.CanExecute(null));
        t.Raise(TransportState.Disconnected, null);
        Assert.False(_sut.SendCommand.CanExecute(null));
    }

    [Fact]
    public async Task Connect_and_Disconnect_commands_follow_the_state()
    {
        Assert.True(_sut.ConnectCommand.CanExecute(null));
        Assert.False(_sut.DisconnectCommand.CanExecute(null));
        await ConnectAsync();
        Assert.False(_sut.ConnectCommand.CanExecute(null));
        Assert.True(_sut.DisconnectCommand.CanExecute(null));
    }

    [Fact]
    public async Task Disconnected_after_failure_shows_the_error_text_in_the_current_language()
    {
        var t = await ConnectAsync();
        t.Raise(TransportState.Failed, "Terminal.Error.DeviceLost");

        Assert.Contains("Device lost", _sut.StatusText);
        Assert.True(_sut.HasError);

        Translator.Instance.SetLanguage("zh-TW");

        Assert.Contains("裝置已中斷", _sut.StatusText);
    }

    [Fact]
    public async Task Status_shows_state_and_byte_counts()
    {
        Assert.Contains("Disconnected", _sut.StatusText);
        var t = await ConnectAsync();
        t.Raise(B("1234567\n"));
        _sut.Session.Flush();
        Assert.Contains("Connected", _sut.StatusText);
        Assert.Contains("RX 8 B", _sut.StatusText);
    }

    [Fact]
    public async Task Save_writes_the_history_to_the_picked_file()
    {
        var t = await ConnectAsync();
        t.Raise(B("one\ntwo\n"));
        _sut.Session.Flush();
        var path = Path.Combine(Path.GetTempPath(), "cattoolbox-monitor-" + Guid.NewGuid().ToString("N") + ".txt");
        _sut.PickSavePath = () => path;
        try
        {
            await _sut.SaveCommand.ExecuteAsync(null);
            var lines = await File.ReadAllLinesAsync(path);
            Assert.Equal(2, lines.Length);
            Assert.EndsWith("two", lines[1]);
        }
        finally { File.Delete(path); }
    }

    [Fact]
    public async Task Cancelling_the_save_dialog_writes_nothing()
    {
        await ConnectAsync();
        _sut.PickSavePath = () => null;
        await _sut.SaveCommand.ExecuteAsync(null);
    }

    [Fact]
    public async Task Clear_empties_the_screen()
    {
        var t = await ConnectAsync();
        t.Raise(B("a\n"));
        _sut.Session.Flush();
        _sut.ClearCommand.Execute(null);
        Assert.Empty(_sut.VisibleRows.Cast<TerminalRow>());
    }

    [Fact]
    public void Refreshing_ports_lists_what_the_catalog_returns()
    {
        _h.Ports.Ports.Add("COM4");
        _sut.Settings.RefreshPortsCommand.Execute(null);
        Assert.Equal(new[] { "COM3", "COM10", "COM4" }, _sut.Settings.Ports);
    }
}
