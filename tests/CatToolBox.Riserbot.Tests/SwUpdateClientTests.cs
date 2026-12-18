using CatToolBox.Core.Riserbot;

namespace CatToolBox.Riserbot.Tests;

public sealed class SwUpdateClientTests : IDisposable
{
    private const string Step = """{"type":"step","number":"2","step":"1","name":"rootfs.ext4.gz","percent":"50"}""";
    private const string Note = """{"type":"message","level":"6","text":"hello"}""";
    private const string Success = """{"type":"status","status":"SUCCESS"}""";
    private const string Done = """{"type":"status","status":"DONE"}""";
    private const string Failure = """{"type":"status","status":"FAILURE"}""";

    private sealed class Settings(int port) : IRiserbotSettingsStore
    {
        public RiserbotSettings Current { get; set; } = new() { Host = "localhost", SwUpdatePort = port };
        public string Token => "token-12345";
        public event EventHandler? Changed { add { } remove { } }
        public void Update(RiserbotSettings settings) => Current = settings;
        public bool SetToken(string token) => true;
    }

    private sealed class Sink<T>(Action<T>? also = null) : IProgress<T>
    {
        public List<T> Items { get; } = [];
        public void Report(T value)
        {
            lock (Items)
                Items.Add(value);
            also?.Invoke(value);
        }
    }

    private readonly FakeSwUpdated _fake = new();
    private readonly string _dir = Path.Combine(Path.GetTempPath(), "cattoolbox-swu-" + Guid.NewGuid().ToString("N"));

    public SwUpdateClientTests() => Directory.CreateDirectory(_dir);

    public void Dispose()
    {
        _fake.Dispose();
        Directory.Delete(_dir, true);
    }

    private string File(string name, long size, string text = "firmware-bytes")
    {
        var path = Path.Combine(_dir, name);
        using var f = new FileStream(path, FileMode.Create);
        var bytes = System.Text.Encoding.ASCII.GetBytes(text);
        f.Write(bytes);
        f.SetLength(Math.Max(size, bytes.Length));
        return path;
    }

    private SwUpdateClient Client(int? port = null, TimeSpan? finish = null) =>
        new(new Settings(port ?? _fake.Port), new HttpClient { Timeout = Timeout.InfiniteTimeSpan }, finish);

    private Task<SwUpdateResult> Run(string path, Sink<double>? uploaded = null, Sink<SwUpdateEvent>? events = null,
        CancellationToken ct = default, SwUpdateClient? client = null) =>
        (client ?? Client()).UploadAsync(path, uploaded ?? new Sink<double>(), events ?? new Sink<SwUpdateEvent>(), ct);

    [Fact]
    public async Task Upload_posts_the_file_as_multipart_field_file_named_update_swu()
    {
        _fake.Script.Add(Success);
        var result = await Run(File("a.swu", 0));
        Assert.Equal(SwUpdateOutcome.Success, result.Outcome);
        Assert.Contains("name=\"file\"", _fake.Head);
        Assert.Contains("filename=\"update.swu\"", _fake.Head);
        Assert.Contains("firmware-bytes", _fake.Body);
    }

    [Fact]
    public async Task No_authorization_header_is_sent()
    {
        _fake.Script.Add(Success);
        await Run(File("a.swu", 0));
        Assert.Null(_fake.Authorization);
    }

    [Fact]
    public async Task Progress_events_are_forwarded_in_order_and_Success_ends_it()
    {
        _fake.Script.AddRange([Step, Note, Success]);
        var events = new Sink<SwUpdateEvent>();
        Assert.Equal(SwUpdateOutcome.Success, (await Run(File("a.swu", 0), events: events)).Outcome);
        Assert.Equal([SwUpdateKind.Progress, SwUpdateKind.Message, SwUpdateKind.Success], events.Items.Select(e => e.Kind));
        Assert.Equal(new SwUpdateEvent(SwUpdateKind.Progress, 50, "1/2 rootfs.ext4.gz"), events.Items[0]);
    }

    [Fact]
    public async Task Socket_closing_right_after_Success_still_gives_Success()
    {
        _fake.Script.AddRange([Success, Done]);   // the real device: SUCCESS, post-update command, DONE, reboot
        _fake.CloseAfterScript = true;
        Assert.Equal(SwUpdateOutcome.Success, (await Run(File("a.swu", 0))).Outcome);
    }

    [Fact]
    public async Task Failure_gives_Failed_with_the_last_message_text()
    {
        _fake.Script.AddRange(["""{"type":"message","level":"3","text":"bad image"}""", Failure]);
        var result = await Run(File("a.swu", 0));
        Assert.Equal(new SwUpdateResult(SwUpdateOutcome.Failed, "bad image"), result);
    }

    [Theory]
    [InlineData(400)]
    [InlineData(401)]
    [InlineData(500)]
    public async Task A_refused_upload_gives_Rejected_with_the_status_code(int status)
    {
        _fake.UploadStatus = status;
        var result = await Run(File("a.swu", 0));
        Assert.Equal(SwUpdateOutcome.Rejected, result.Outcome);
        Assert.Contains(status.ToString(), result.Detail);
    }

    [Fact]
    public async Task Nothing_listening_gives_Unreachable()
    {
        var port = _fake.Port;
        _fake.Dispose();
        Assert.Equal(SwUpdateOutcome.Unreachable, (await Run(File("a.swu", 0), client: Client(port))).Outcome);
    }

    [Fact]
    public async Task A_missing_file_gives_Rejected_and_touches_nothing()
    {
        var result = await Run(Path.Combine(_dir, "nope.swu"));
        Assert.Equal(SwUpdateOutcome.Rejected, result.Outcome);
        Assert.Equal(0, _fake.BytesReceived);
    }

    [Fact]
    public async Task Socket_closing_without_a_result_gives_ConnectionLost_not_Success()
    {
        _fake.Script.Add(Step);
        _fake.CloseAfterScript = true;
        Assert.Equal(SwUpdateOutcome.ConnectionLost, (await Run(File("a.swu", 0))).Outcome);
    }

    [Fact]
    public async Task A_200_from_upload_alone_is_not_Success()
    {
        // No SUCCESS yet and the socket stays open: the client keeps waiting, and gives up after its timeout.
        var result = await Run(File("a.swu", 0), client: Client(finish: TimeSpan.FromMilliseconds(300)));
        Assert.Equal(SwUpdateOutcome.ConnectionLost, result.Outcome);
    }

    [Fact]
    public async Task Cancelling_during_the_upload_gives_Cancelled_and_stops_sending()
    {
        const int size = 16 << 20;
        _fake.ReadDelayMs = 20;
        using var cts = new CancellationTokenSource();
        var task = Run(File("big.swu", size), ct: cts.Token);
        Assert.True(await _fake.WaitAsync(() => _fake.BytesReceived > 0));
        cts.Cancel();
        Assert.Equal(SwUpdateOutcome.Cancelled, (await task).Outcome);
        await Task.Delay(300);
        Assert.True(_fake.BytesReceived < size);
    }

    [Fact]
    public async Task A_large_file_is_streamed_not_buffered()
    {
        const long size = 96L << 20;
        _fake.Script.Add(Success);
        var baseline = GC.GetTotalMemory(true);
        long peak = 0;
        var uploaded = new Sink<double>(_ => peak = Math.Max(peak, GC.GetTotalMemory(false)));
        Assert.Equal(SwUpdateOutcome.Success, (await Run(File("big.swu", size), uploaded)).Outcome);
        Assert.True(peak - baseline < 40L << 20, $"memory grew by {(peak - baseline) >> 20} MB");
        Assert.True(_fake.BytesReceived > size);
    }

    [Fact]
    public async Task The_upload_fraction_reaches_1_and_never_decreases()
    {
        _fake.Script.Add(Success);
        var uploaded = new Sink<double>();
        await Run(File("a.swu", 1 << 20), uploaded);
        Assert.Equal(1.0, uploaded.Items[^1]);
        Assert.Equal(uploaded.Items.Order(), uploaded.Items);
    }

    [Fact]
    public async Task A_chinese_path_works()
    {
        _fake.Script.Add(Success);
        var folder = Path.Combine(_dir, "更新檔");
        Directory.CreateDirectory(folder);
        var path = Path.Combine(folder, "韌體.swu");
        System.IO.File.WriteAllText(path, "firmware-bytes");
        Assert.Equal(SwUpdateOutcome.Success, (await Run(path)).Outcome);
        Assert.Contains("filename=\"update.swu\"", _fake.Head);
    }
}
