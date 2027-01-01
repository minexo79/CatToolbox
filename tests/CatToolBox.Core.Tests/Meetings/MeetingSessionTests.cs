using CatToolBox.Core.Abstractions;
using CatToolBox.Core.Meetings;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Time.Testing;
using NSubstitute;

namespace CatToolBox.Core.Tests.Meetings;

public sealed class MeetingSessionTests : IDisposable
{
    private readonly string _dir = Directory.CreateTempSubdirectory().FullName;
    private readonly FakeSource _mic = new(Speaker.Me, 16000);
    private readonly FakeSource _speakers = new(Speaker.Others, 48000);
    private readonly FakeTimeProvider _clock = new(new DateTimeOffset(2026, 12, 30, 13, 18, 0, TimeSpan.Zero));
    private readonly ISpeechModelStore _models = Substitute.For<ISpeechModelStore>();
    private readonly ILlmClientFactory _llms = Substitute.For<ILlmClientFactory>();
    private readonly ILlmClient _llm = Substitute.For<ILlmClient>();
    private readonly List<string> _requests = [];
    private readonly FakeRecognizers _speech;
    private readonly MeetingSession _sut;

    public MeetingSessionTests()
    {
        _models.State.Returns(ModelState.Ready);
        _llms.Create(Arg.Any<MeetingSettings>()).Returns(_llm);
        Answer(n => $"minutes {n}");
        var settings = Substitute.For<ISettingsService>();
        settings.Current.Returns(new AppSettings());
        var paths = Substitute.For<IAppPaths>();
        paths.MeetingsDirectory.Returns(_dir);
        _speech = new FakeRecognizers([_mic, _speakers]);
        _sut = new MeetingSession(_models, _speech, _speech, _llms, settings, paths, _clock, NullLogger<MeetingSession>.Instance);
    }

    public void Dispose() => Directory.Delete(_dir, true);

    private void Answer(Func<int, string> answer) =>
        _llm.CompleteAsync(Arg.Any<string>(), Arg.Any<string>(), Arg.Any<CancellationToken>()).Returns(call =>
        {
            _requests.Add(call.ArgAt<string>(1));
            return Task.FromResult(answer(_requests.Count));
        });

    private Task<StartResult> Start() => _sut.StartAsync("週會", MeetingDocumentTests.Labels, "繁體中文");

    private static async Task Until(Func<bool> condition)
    {
        for (var i = 0; i < 500 && !condition(); i++)
            await Task.Delay(10);
        Assert.True(condition());
    }

    private string FileText() => File.ReadAllText(Assert.Single(Directory.GetFiles(_dir)));

    [Fact]
    public async Task Start_without_model_or_device_reports_why()
    {
        _models.State.Returns(ModelState.Missing);
        Assert.Equal(StartResult.NoModel, await Start());
        Assert.Equal("Meeting.Problem.NoModel", _sut.Problem);

        _models.State.Returns(ModelState.Ready);
        _mic.RefuseToStart = _speakers.RefuseToStart = true;
        Assert.Equal(StartResult.NoAudioDevice, await Start());
        Assert.Equal(MeetingState.Idle, _sut.State);

        _mic.RefuseToStart = _speakers.RefuseToStart = false;
        _speech.Broken = true;
        Assert.Equal(StartResult.Failed, await Start());
        Assert.Equal(MeetingState.Idle, _sut.State);
        Assert.Empty(Directory.GetFiles(_dir));
    }

    [Fact]
    public async Task One_missing_device_still_records_with_the_other()
    {
        _mic.RefuseToStart = true;

        Assert.Equal(StartResult.Started, await Start());
        _speakers.Say("只有喇叭");

        await Until(() => _sut.Lines.Count == 1);
        Assert.True(_mic.Disposed);
        Assert.Equal("Meeting.Problem.Device", _sut.Problem);
    }

    [Fact]
    public async Task Final_sentences_are_appended_to_the_file_while_recording()
    {
        await Start();

        _mic.Say("打字中", final: false);
        await Until(() => _sut.Partials.GetValueOrDefault(Speaker.Me) == "打字中");
        _mic.Say("打字完成");
        await Until(() => _sut.Lines.Count == 1);

        Assert.False(_sut.Partials.ContainsKey(Speaker.Me));
        Assert.Contains("# 會議紀錄：週會", FileText());
        Assert.Contains("- `00:00:00` **我**：打字完成", FileText());
        Assert.Equal(TimeSpan.FromSeconds(0.1), _sut.Lines[0].At);   // when the sentence began, not when it ended
    }

    [Fact]
    public async Task A_line_is_in_the_file_as_soon_as_it_can_be_seen()
    {
        await Start();
        var file = Assert.Single(Directory.GetFiles(_dir));

        for (var i = 1; i <= 300; i++)
        {
            _mic.Say($"第{i}句");
            var spin = new SpinWait();
            while (_sut.Lines.Count < i)
                spin.SpinOnce(sleep1Threshold: -1);   // no sleeping: look the moment the line appears

            using var shared = new FileStream(file, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
            Assert.Contains($"第{i}句\n", new StreamReader(shared).ReadToEnd());
        }
    }

    [Fact]
    public async Task Summarizes_every_interval_and_only_new_lines()
    {
        await Start();
        _mic.Say("第一句");
        await Until(() => _sut.Lines.Count == 1);

        _clock.Advance(TimeSpan.FromMinutes(3));
        await Until(() => _sut.Summary == "minutes 1");
        _speakers.Say("第二句");
        await Until(() => _sut.Lines.Count == 2);
        _clock.Advance(TimeSpan.FromMinutes(3));
        await Until(() => _sut.Summary == "minutes 2");

        Assert.Contains("第二句", _requests[1]);
        Assert.DoesNotContain("第一句", _requests[1]);
        Assert.NotNull(_sut.SummaryAt);
    }

    [Fact]
    public async Task Silence_adds_no_lines_and_no_llm_calls()
    {
        await Start();

        _clock.Advance(TimeSpan.FromMinutes(10));
        await Task.Delay(300);
        await _sut.SummarizeNowAsync();

        Assert.Empty(_sut.Lines);
        Assert.Empty(_requests);
    }

    [Fact]
    public async Task Failed_summary_is_retried_with_the_same_lines_and_respects_retry_after()
    {
        Answer(n => n == 1 ? throw new LlmException("HTTP 429", TimeSpan.FromMinutes(5)) : "ok");
        await Start();
        _mic.Say("重要的事");
        await Until(() => _sut.Lines.Count == 1);

        await _sut.SummarizeNowAsync();
        Assert.Equal("Meeting.Problem.Summary", _sut.Problem);
        await _sut.SummarizeNowAsync();
        Assert.Single(_requests);   // still waiting

        _clock.Advance(TimeSpan.FromMinutes(6));
        await Until(() => _sut.Summary == "ok");
        Assert.Contains("重要的事", _requests[1]);
        Assert.Equal("", _sut.Problem);
    }

    [Fact]
    public async Task Stop_writes_summary_and_transcript()
    {
        await Start();
        _mic.Say("開始了");
        _speakers.Stream.Tail = "最後半句";
        _speakers.Say("說到一半", final: false);
        await Until(() => _sut.Lines.Count == 1);

        var result = await _sut.StopAsync();

        Assert.True(result!.SummaryComplete);
        Assert.Equal(MeetingState.Idle, _sut.State);
        var text = File.ReadAllText(result.FilePath);
        Assert.Contains("minutes 1", text);
        Assert.Contains("開始了", text);
        Assert.Contains("**其他人**：最後半句", text);
        Assert.True(_mic.Stopped && _mic.Disposed && _speakers.Disposed && _speech.Disposed);
        Assert.Single(Directory.GetFiles(_dir));
    }

    [Fact]
    public async Task Stop_saves_the_file_when_the_final_summary_hangs()
    {
        _llm.CompleteAsync(Arg.Any<string>(), Arg.Any<string>(), Arg.Any<CancellationToken>())
            .Returns(new TaskCompletionSource<string>().Task);   // ignores cancellation too
        await Start();
        _mic.Say("沒人回應");
        await Until(() => _sut.Lines.Count == 1);

        var stop = _sut.StopAsync();
        for (var i = 0; i < 500 && !stop.IsCompleted; i++)
        {
            _clock.Advance(MeetingSession.FinalSummaryTimeout);
            await Task.Delay(10);
        }

        var result = await stop.WaitAsync(TimeSpan.FromSeconds(5));
        Assert.False(result!.SummaryComplete);
        var text = File.ReadAllText(result.FilePath);
        Assert.Contains("摘要未涵蓋此時間之後 00:00:00", text);
        Assert.Contains("沒人回應", text);
    }

    [Fact]
    public async Task Without_an_llm_it_still_records_and_saves()
    {
        _llms.Create(Arg.Any<MeetingSettings>()).Returns((ILlmClient?)null);
        await Start();
        _mic.Say("只要逐字稿");
        await Until(() => _sut.Lines.Count == 1);

        var result = await _sut.StopAsync();

        Assert.True(result!.SummaryComplete);
        var text = File.ReadAllText(result.FilePath);
        Assert.Contains("只要逐字稿", text);
        Assert.DoesNotContain("摘要未涵蓋", text);
    }

    [Fact]
    public async Task A_lost_device_stops_only_that_source()
    {
        await Start();

        _mic.Fail();
        _speakers.Say("還在錄");

        await Until(() => _sut.Lines.Count == 1);
        Assert.True(_mic.Stopped);
        Assert.False(_speakers.Stopped);
        Assert.Equal("Meeting.Problem.Device", _sut.Problem);
        Assert.Equal(MeetingState.Recording, _sut.State);
    }

    [Fact]
    public async Task Start_and_stop_ignore_calls_in_the_wrong_state()
    {
        Assert.Null(await _sut.StopAsync());
        await Start();
        Assert.Equal(StartResult.Busy, await Start());

        var one = _sut.StopAsync();
        var two = _sut.StopAsync();

        Assert.Single(new[] { await one, await two }, r => r is not null);
    }

    [Fact]
    public async Task A_long_sleep_is_not_filled_with_silence_and_stop_still_works()
    {
        await Start();

        _clock.Advance(TimeSpan.FromHours(14));
        await Until(() => _speakers.Stream.LargestChunk > 0);
        await Task.Delay(300);
        _mic.Say("醒來之後");
        await Until(() => _sut.Lines.Count == 1);
        var result = await _sut.StopAsync().WaitAsync(TimeSpan.FromSeconds(10));

        Assert.True(_speakers.Stream.LargestChunk <= _speakers.SampleRate * 6);
        Assert.InRange(_sut.Lines[0].At, TimeSpan.FromHours(13), TimeSpan.FromHours(15));
        Assert.Equal(MeetingState.Idle, _sut.State);
        Assert.Contains("醒來之後", File.ReadAllText(result!.FilePath));
    }

    [Fact]
    public async Task Stop_saves_and_returns_to_idle_when_recognition_has_crashed()
    {
        await Start();
        _mic.Say("壞掉之前");
        await Until(() => _sut.Lines.Count == 1);
        var thrown = false;
        _sut.Changed += (_, _) =>
        {
            if (_sut.State != MeetingState.Recording)
                return;
            thrown = true;
            throw new InvalidOperationException("pump fault");
        };
        _clock.Advance(TimeSpan.FromSeconds(2));
        await Until(() => thrown);

        var result = await _sut.StopAsync().WaitAsync(TimeSpan.FromSeconds(10));

        Assert.Equal(MeetingState.Idle, _sut.State);
        Assert.Contains("壞掉之前", File.ReadAllText(result!.FilePath));
    }

    [Fact]
    public async Task A_locked_file_is_saved_under_another_name()
    {
        await Start();
        _mic.Say("檔案被佔用");
        await Until(() => _sut.Lines.Count == 1);
        var original = Assert.Single(Directory.GetFiles(_dir));
        MeetingResult? result;
        using (new FileStream(original, FileMode.Open, FileAccess.Read, FileShare.ReadWrite))
            result = await _sut.StopAsync();

        Assert.True(result!.Saved);
        Assert.EndsWith(" (2).md", result.FilePath);
        Assert.Contains("minutes 1", File.ReadAllText(result.FilePath));
        Assert.Empty(Directory.GetFiles(_dir, "*.tmp"));
    }

    [Fact]
    public async Task A_file_that_cannot_be_written_is_not_reported_as_saved()
    {
        await Start();
        _mic.Say("寫不進去");
        await Until(() => _sut.Lines.Count == 1);
        Directory.CreateDirectory(Assert.Single(Directory.GetFiles(_dir)) + ".tmp");

        var result = await _sut.StopAsync();

        Assert.False(result!.Saved);
        Assert.Equal("Meeting.Problem.Write", _sut.Problem);
    }

    [Fact]
    public async Task Losing_a_device_is_announced_and_a_summary_does_not_hide_it()
    {
        var notices = new List<string>();
        _sut.Notice += notices.Add;
        await Start();
        _mic.Fail();
        _speakers.Say("還有一邊");
        await Until(() => _sut.Lines.Count == 1);

        await _sut.SummarizeNowAsync();
        Assert.Equal("Meeting.Problem.Device", _sut.Problem);
        _speakers.Fail();

        Assert.Equal("Meeting.Problem.AllDevices", _sut.Problem);
        Assert.Equal(["Meeting.Problem.Device", "Meeting.Problem.AllDevices"], notices);
    }

    [Fact]
    public async Task A_new_default_device_is_announced()
    {
        var notices = new List<string>();
        _sut.Notice += notices.Add;
        await Start();

        _speakers.SwitchDefault();

        Assert.Equal("Meeting.Problem.DeviceChanged", _sut.Problem);
        Assert.Equal(["Meeting.Problem.DeviceChanged"], notices);
        Assert.False(_speakers.Stopped);
    }

    [Fact]
    public async Task Says_while_it_is_waiting_for_a_summary()
    {
        var answer = new TaskCompletionSource<string>();
        _llm.CompleteAsync(Arg.Any<string>(), Arg.Any<string>(), Arg.Any<CancellationToken>()).Returns(answer.Task);
        await Start();
        _mic.Say("一句");
        await Until(() => _sut.Lines.Count == 1);
        var seen = new List<bool>();
        _sut.Changed += (_, _) => seen.Add(_sut.IsSummarizing);
        Assert.False(_sut.IsSummarizing);

        var summarizing = _sut.SummarizeNowAsync();
        await Until(() => _sut.IsSummarizing);
        answer.SetResult("好了");
        await summarizing;

        Assert.False(_sut.IsSummarizing);
        Assert.Contains(true, seen);
        Assert.False(seen[^1]);
    }

    [Fact]
    public async Task After_stopping_a_failed_summary_does_not_promise_another_try()
    {
        _llm.CompleteAsync(Arg.Any<string>(), Arg.Any<string>(), Arg.Any<CancellationToken>())
            .Returns(Task.FromException<string>(new TaskCanceledException()));
        await Start();
        _mic.Say("一句");
        await Until(() => _sut.Lines.Count == 1);
        await _sut.SummarizeNowAsync();
        Assert.Equal("Meeting.Problem.Summary", _sut.Problem);

        var result = await _sut.StopAsync();

        Assert.False(result!.SummaryComplete);
        Assert.Equal("Meeting.Problem.SummaryFinal", _sut.Problem);
    }

    [Fact]
    public async Task A_second_meeting_starts_clean()
    {
        await Start();
        _mic.Say("上一場");
        await Until(() => _sut.Lines.Count == 1);
        await _sut.StopAsync();

        await Start();

        Assert.Empty(_sut.Lines);
        Assert.Equal("", _sut.Summary);
        Assert.Equal(2, Directory.GetFiles(_dir).Length);
    }
}
