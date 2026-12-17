using System.IO;
using System.Text;
using CatToolBox.App.Terminals;
using CatToolBox.Core.Terminals;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Time.Testing;

namespace CatToolBox.App.Tests.Terminals;

public sealed class TransportSessionTests : IAsyncDisposable
{
    private readonly FakeTransportFactory _factory = new();
    private readonly FakeTimeProvider _clock = new(new DateTimeOffset(2026, 12, 15, 12, 0, 0, TimeSpan.Zero));
    private readonly TransportSession _sut;

    public TransportSessionTests() =>
        _sut = new TransportSession(_factory, new ImmediateDispatcher(), _clock, NullLogger<TransportSession>.Instance);

    public async ValueTask DisposeAsync() => await _sut.DisposeAsync();

    private async Task<FakeTransport> ConnectAsync()
    {
        await _sut.ConnectAsync(new TcpOptions("h", 1), null);
        return _factory.Last;
    }

    private static byte[] B(string s) => Encoding.UTF8.GetBytes(s);

    [Fact]
    public async Task Received_bytes_become_rows_only_after_Flush()
    {
        var t = await ConnectAsync();
        await Task.Run(() => t.Raise(B("one\ntwo\n")));

        Assert.Empty(_sut.Rows);
        _sut.Flush();

        Assert.Equal(new[] { "one", "two" }, _sut.Rows.Select(r => r.Text));
        Assert.All(_sut.Rows, r => Assert.Equal(RowDirection.Rx, r.Direction));
        Assert.Equal(8, _sut.RxBytes);
    }

    [Fact]
    public async Task Rows_are_trimmed_to_MaxRows_but_History_keeps_everything()
    {
        _sut.MaxRows = 3;
        var t = await ConnectAsync();
        t.Raise(B("1\n2\n3\n4\n5\n"));
        _sut.Flush();

        Assert.Equal(new[] { "3", "4", "5" }, _sut.Rows.Select(r => r.Text));
        Assert.Equal(5, _sut.History.Count);
    }

    [Fact]
    public async Task Send_records_a_Tx_row_and_counts_TxBytes()
    {
        var t = await ConnectAsync();
        await _sut.SendAsync(B("AT\r\n"));

        Assert.Equal(new[] { B("AT\r\n") }, t.Sent);
        var row = Assert.Single(_sut.Rows);
        Assert.Equal(RowDirection.Tx, row.Direction);
        Assert.Equal("AT", row.Text);
        Assert.Equal(4, _sut.TxBytes);
    }

    [Fact]
    public async Task Send_when_not_connected_does_nothing_and_does_not_throw()
    {
        await _sut.SendAsync(B("x"));
        Assert.Empty(_sut.Rows);
        Assert.Equal(0, _sut.TxBytes);

        var t = await ConnectAsync();
        t.Raise(TransportState.Disconnected, null);
        await _sut.SendAsync(B("x"));
        Assert.Empty(t.Sent);
    }

    [Fact]
    public async Task Transport_failure_keeps_rows_and_adds_an_Info_row_with_the_key()
    {
        var t = await ConnectAsync();
        t.Raise(B("before\n"));
        _sut.Flush();

        t.Raise(TransportState.Failed, "Terminal.Error.DeviceLost");

        Assert.Equal(TransportState.Failed, _sut.State);
        Assert.Equal("Terminal.Error.DeviceLost", _sut.ErrorKey);
        Assert.False(_sut.IsConnected);
        Assert.Equal("before", _sut.Rows[0].Text);
        var info = _sut.Rows[^1];
        Assert.Equal(RowDirection.Info, info.Direction);
        Assert.Equal("Terminal.Error.DeviceLost", info.Text);
    }

    [Fact]
    public async Task Reconnect_disposes_the_previous_transport()
    {
        var first = await ConnectAsync();
        var second = await ConnectAsync();

        Assert.True(first.Disposed);
        Assert.False(second.Disposed);
        Assert.True(_sut.IsConnected);
    }

    [Fact]
    public async Task Connect_passes_options_and_credentials_to_the_factory()
    {
        var options = new SshOptions("h", 22, "u");
        var creds = new SshCredentials("pw", null);
        await _sut.ConnectAsync(options, creds);

        Assert.Equal((options, creds), Assert.Single(_factory.Requests));
    }

    [Fact]
    public async Task Clear_empties_Rows_and_counters_but_not_History()
    {
        var t = await ConnectAsync();
        t.Raise(B("a\nb\n"));
        _sut.Flush();

        _sut.Clear();

        Assert.Empty(_sut.Rows);
        Assert.Equal(0, _sut.RxBytes);
        Assert.Equal(2, _sut.History.Count);
    }

    [Fact]
    public async Task SaveAsync_writes_the_whole_history_with_the_given_formatter()
    {
        var t = await ConnectAsync();
        _sut.MaxRows = 1;
        t.Raise(B("a\nb\nc\n"));
        _sut.Flush();
        var path = Path.Combine(Path.GetTempPath(), "cattoolbox-save-" + Guid.NewGuid().ToString("N") + ".txt");
        try
        {
            await _sut.SaveAsync(path, r => $"{r.Direction}:{r.Text}");
            Assert.Equal(new[] { "Rx:a", "Rx:b", "Rx:c" }, await File.ReadAllLinesAsync(path));
        }
        finally { File.Delete(path); }
    }

    [Fact]
    public async Task Dispose_disconnects_and_ignores_later_events()
    {
        var t = await ConnectAsync();
        await _sut.DisposeAsync();

        Assert.True(t.Disposed);
        t.Raise(B("late\n"));
        t.Raise(TransportState.Failed, "Terminal.Error.Closed");
        _sut.Flush();

        Assert.Empty(_sut.Rows);
        Assert.NotEqual(TransportState.Failed, _sut.State);
    }

    [Fact]
    public async Task Large_burst_without_newline_arrives_as_bounded_rows()
    {
        var t = await ConnectAsync();
        t.Raise(B(new string('x', 1_000_000)));
        _sut.Flush();

        Assert.NotEmpty(_sut.Rows);
        Assert.All(_sut.Rows, r => Assert.True(r.Text.Length <= 4096));
        Assert.Equal(1_000_000, _sut.RxBytes);
    }

    [Fact]
    public async Task An_unfinished_line_is_shown_once_the_line_has_gone_quiet()
    {
        var t = await ConnectAsync();
        t.Raise(B("pi@host:~$ "));
        _sut.Flush();
        Assert.Empty(_sut.Rows); // may still be growing

        _sut.Flush();            // a whole tick without new data: it is a prompt, show it
        var row = Assert.Single(_sut.Rows);
        Assert.Equal("pi@host:~$ ", row.Text);
        Assert.True(row.Partial);
    }

    [Fact]
    public async Task Raw_packets_are_raised_in_order_on_Flush()
    {
        var packets = new List<byte[]>();
        _sut.Data += packets.Add;
        var t = await ConnectAsync();
        t.Raise(B("ab"));
        t.Raise(B("c\n"));
        Assert.Empty(packets);

        _sut.Flush();

        Assert.Equal(new[] { B("ab"), B("c\n") }, packets);
    }

    [Fact]
    public async Task Chunk_is_raised_for_every_new_row()
    {
        var seen = new List<TerminalRow>();
        _sut.Chunk += seen.Add;
        var t = await ConnectAsync();
        t.Raise(B("a\nb\n"));
        _sut.Flush();
        Assert.Equal(new[] { "a", "b" }, seen.Select(r => r.Text));
    }
}
