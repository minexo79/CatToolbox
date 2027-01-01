using System.Text;
using System.Threading.Channels;
using CatToolBox.Core.Abstractions;
using Microsoft.Extensions.Logging;

namespace CatToolBox.Core.Meetings;

public enum MeetingState { Idle, Starting, Recording, Stopping }
public enum StartResult { Started, NoModel, NoAudioDevice, Busy, Failed }
/// <param name="Saved">False when the finished file could not be written; the sentences written while recording remain.</param>
public sealed record MeetingResult(string FilePath, bool SummaryComplete, bool Saved = true);

/// <summary>
/// One meeting at a time: audio → sentences → Markdown file, with a rolling LLM summary.
///
///   capture threads --> channel --> one pump task --> recognizer streams --> lines (each appended to the file)
///   timer every N minutes --> summarise the lines not yet covered
///   stop --> sources off, drain, finish streams, last summary (bounded), rewrite the file
///
/// The log never receives transcript or summary text.
/// </summary>
public sealed class MeetingSession(
    ISpeechModelStore models, ISpeechRecognizerFactory recognizers, IAudioSourceFactory audio, ILlmClientFactory llms,
    ISettingsService settings, IAppPaths paths, TimeProvider clock, ILogger<MeetingSession> logger)
{
    public static readonly TimeSpan FinalSummaryTimeout = TimeSpan.FromSeconds(60);
    private const string NoModelProblem = "Meeting.Problem.NoModel", NoDeviceProblem = "Meeting.Problem.NoDevice",
        StartProblem = "Meeting.Problem.Start", DeviceProblem = "Meeting.Problem.Device",
        WriteProblem = "Meeting.Problem.Write", SummaryProblem = "Meeting.Problem.Summary",
        SummaryFinalProblem = "Meeting.Problem.SummaryFinal",
        RecognizeProblem = "Meeting.Problem.Recognize", AllDevicesProblem = "Meeting.Problem.AllDevices",
        DeviceChangedProblem = "Meeting.Problem.DeviceChanged";

    // Silence is only needed to end a sentence; a long gap (the computer slept) moves the clock on instead.
    private const double MaxSilenceFill = 5;
    private static readonly TimeSpan DrainTimeout = TimeSpan.FromSeconds(30);

    private sealed class Track(IAudioSource source, ISpeechStream stream)
    {
        public IAudioSource Source { get; } = source;
        public ISpeechStream Stream { get; } = stream;
        public double Seconds;
        public TimeSpan? SentenceStart;
    }

    private readonly Lock _gate = new();
    private readonly List<TranscriptLine> _lines = [];
    private readonly Dictionary<Speaker, string> _partials = [];
    private List<Track> _tracks = [];
    private Channel<(Track Track, float[] Samples)>? _audio;
    private ISpeechRecognizer? _recognizer;
    private Task _pump = Task.CompletedTask;
    private Task<bool> _summarizing = Task.FromResult(true);
    private ITimer? _timer;
    private MeetingLabels? _labels;
    private string _language = "", _title = "", _path = "";
    private DateTime _started;
    private long _startStamp;
    private TimeSpan _duration;
    private int _covered;
    private int _generation;
    private DateTimeOffset _notBefore;
    private string _problem = "";
    private bool _summaryFailed;
    private int _lost;
    private int _calls;

    public MeetingState State { get; private set; }
    public TimeSpan Elapsed => State is MeetingState.Recording ? clock.GetElapsedTime(_startStamp) : _duration;
    public IReadOnlyList<TranscriptLine> Lines { get { lock (_gate) return [.. _lines]; } }
    public IReadOnlyDictionary<Speaker, string> Partials { get { lock (_gate) return new Dictionary<Speaker, string>(_partials); } }
    public string Summary { get; private set; } = "";
    public DateTimeOffset? SummaryAt { get; private set; }

    /// <summary>The file of the current or the last meeting; empty before the first one.</summary>
    public string FilePath => _path;

    /// <summary>How many of <see cref="Lines"/> the summary covers.</summary>
    public int CoveredLines => _covered;

    /// <summary>How long stopping waits for the last summary.</summary>
    public TimeSpan SummaryTimeout { get; set; } = FinalSummaryTimeout;

    /// <summary>True while the LLM is being asked, so the screen can say it is waiting.</summary>
    public bool IsSummarizing => State != MeetingState.Idle && Volatile.Read(ref _calls) > 0;

    /// <summary>Localization key of the latest problem; empty when there is none.</summary>
    public string Problem => _problem.Length > 0 ? _problem
        : !_summaryFailed ? ""
        : State == MeetingState.Idle ? SummaryFinalProblem : SummaryProblem;

    /// <summary>Something about the audio the user should hear of even with no window open (a localization key).</summary>
    public event Action<string>? Notice;

    /// <summary>May be raised on a background thread.</summary>
    public event EventHandler? Changed;

    public async Task<StartResult> StartAsync(string title, MeetingLabels labels, string summaryLanguage)
    {
        lock (_gate)
        {
            if (State != MeetingState.Idle)
                return StartResult.Busy;
            State = MeetingState.Starting;
            _lines.Clear();
            _partials.Clear();
        }

        _generation++;
        Summary = _problem = "";
        _summaryFailed = false;
        _lost = 0;
        _calls = 0;
        SummaryAt = null;
        _covered = 0;
        _notBefore = default;
        _duration = default;
        _summarizing = Task.FromResult(true);
        (_title, _labels, _language) = (title, labels, summaryLanguage);
        Raise();

        if (models.State != ModelState.Ready)
            return Abort(StartResult.NoModel, NoModelProblem);

        try
        {
            var sources = audio.Open();
            if (sources.Count == 0)
                return Abort(StartResult.NoAudioDevice, NoDeviceProblem);
            _tracks = [];
            try
            {
                _recognizer = await Task.Run(() => recognizers.Create(models.Directory));
                _tracks = [.. sources.Select(s => new Track(s, _recognizer.CreateStream(s.SampleRate)))];
            }
            catch
            {
                foreach (var source in sources)
                    source.Dispose();
                throw;
            }

            _audio = Channel.CreateUnbounded<(Track, float[])>(new UnboundedChannelOptions { SingleReader = true });
            _startStamp = clock.GetTimestamp();
            foreach (var track in _tracks.ToArray())
                StartTrack(track);
            if (_tracks.Count == 0)
                return Abort(StartResult.NoAudioDevice, NoDeviceProblem);

            _started = clock.GetLocalNow().DateTime;
            CreateFile();
        }
        catch (Exception ex)
        {
            logger.LogError(ex, "The meeting recording could not start");
            return Abort(StartResult.Failed, StartProblem);
        }

        State = MeetingState.Recording;
        _pump = Task.Run(PumpAsync);
        var interval = TimeSpan.FromMinutes(settings.Current.Meeting.IntervalMinutes);
        _timer = clock.CreateTimer(_ => _ = SummarizeNowAsync(), null, interval, interval);
        Raise();
        return StartResult.Started;
    }

    public async Task<MeetingResult?> StopAsync()
    {
        lock (_gate)
        {
            if (State != MeetingState.Recording)
                return null;
            _duration = clock.GetElapsedTime(_startStamp);
            State = MeetingState.Stopping;
        }

        var complete = false;
        var saved = false;
        var drained = false;
        try
        {
            Raise();
            _timer?.Dispose();
            foreach (var track in _tracks)
                Quietly(track.Source.Stop);
            _audio!.Writer.TryComplete();
            drained = await DrainAsync();
            if (drained)
            {
                foreach (var track in _tracks)
                {
                    try
                    {
                        Commit(track, track.Stream.Finish());
                    }
                    catch (Exception ex)
                    {
                        logger.LogError(ex, "The last sentence could not be recognised");
                    }
                }
            }

            complete = await FinalSummaryAsync();
            TimeSpan? notCovered = null;
            var lines = Lines;
            if (!complete && _covered < lines.Count)
                notCovered = lines.Skip(_covered).Min(l => l.At);
            saved = await SaveFinalAsync(lines, notCovered);
        }
        catch (Exception ex)
        {
            logger.LogError(ex, "The meeting could not be stopped cleanly");
            _problem = WriteProblem;
        }
        finally
        {
            _generation++;   // a summary that is still running must not change anything any more
            // A recognition task still running keeps using the native objects: they are left to it.
            if (!drained)
            {
                foreach (var track in _tracks)
                    Quietly(track.Source.Dispose);
                _tracks = [];
                _recognizer = null;
            }

            Release();
            lock (_gate)
                _partials.Clear();
            State = MeetingState.Idle;
            Raise();
        }

        return new MeetingResult(_path, complete, saved);
    }

    /// <returns>False when the recognition task did not finish in time.</returns>
    private async Task<bool> DrainAsync()
    {
        try
        {
            await _pump.WaitAsync(DrainTimeout);
        }
        catch (TimeoutException)
        {
            logger.LogError("Speech recognition did not finish in time");
            _problem = RecognizeProblem;
            return false;
        }
        catch (Exception ex)
        {
            logger.LogError(ex, "The recognition task failed");
            _problem = RecognizeProblem;
        }

        return true;
    }

    /// <summary>Summarises the lines not yet covered; joins the summary already running.</summary>
    public Task SummarizeNowAsync()
    {
        lock (_gate)
        {
            if (State != MeetingState.Recording || clock.GetUtcNow() < _notBefore)
                return Task.CompletedTask;
            if (_summarizing.IsCompleted)
                _summarizing = SummarizeAsync(_generation, CancellationToken.None);
            return _summarizing;
        }
    }

    /// <returns>True when nothing is left to summarise, or no service is set up.</returns>
    private async Task<bool> SummarizeAsync(int generation, CancellationToken ct)
    {
        await Task.Yield();   // never run inside the caller's lock
        var meeting = settings.Current.Meeting;
        try
        {
            if (llms.Create(meeting) is not { } client)
                return true;
            var added = Lines.Skip(_covered).ToList();
            if (added.Count == 0)
                return true;
            try
            {
                Interlocked.Increment(ref _calls);
                Raise();
                SummaryProgress progress;
                try
                {
                    progress = await new MeetingSummarizer(client, _language, _labels!).UpdateAsync(Summary, added, ct);
                }
                finally
                {
                    // A call left over from an earlier meeting does not count against this one.
                    if (generation == _generation)
                        Interlocked.Decrement(ref _calls);
                }

                Apply(generation, progress);
                if (generation == _generation)
                    _summaryFailed = false;
                Raise();
                return true;
            }
            catch (SummaryException ex)
            {
                Apply(generation, ex.Progress);
                if (generation == _generation)
                {
                    _summaryFailed = true;
                    if (ex.InnerException is LlmException { RetryAfter: { } wait })
                        _notBefore = clock.GetUtcNow() + wait;
                }

                logger.LogWarning("The meeting summary failed: {Reason}", ex.Message);
            }
        }
        catch (Exception ex)
        {
            logger.LogWarning("The meeting summary failed: {Error}", ex.GetType().Name);
            if (generation == _generation)
                _summaryFailed = true;
        }

        Raise();
        return false;
    }

    private void Apply(int generation, SummaryProgress progress)
    {
        if (generation != _generation || progress.CoveredLines == 0)
            return;
        Summary = progress.Summary;
        SummaryAt = clock.GetLocalNow();
        _covered += progress.CoveredLines;
    }

    private async Task<bool> FinalSummaryAsync()
    {
        using var cancel = new CancellationTokenSource(SummaryTimeout, clock);
        var generation = _generation;
        async Task<bool> Run()
        {
            await _summarizing;
            return await SummarizeAsync(generation, cancel.Token);
        }

        try
        {
            return await Run().WaitAsync(SummaryTimeout, clock);
        }
        catch (Exception ex) when (ex is TimeoutException or OperationCanceledException)
        {
            logger.LogWarning("The last meeting summary took too long");
            _summaryFailed = true;
            return false;
        }
    }

    private void StartTrack(Track track)
    {
        var writer = _audio!.Writer;
        track.Source.Samples += samples => writer.TryWrite((track, samples));
        track.Source.Failed += error =>
        {
            logger.LogWarning("The {Speaker} audio device stopped: {Error}", track.Source.Speaker, error);
            Quietly(track.Source.Stop);
            Tell(Interlocked.Increment(ref _lost) >= _tracks.Count ? AllDevicesProblem : DeviceProblem);
        };
        track.Source.DefaultChanged += () => Tell(DeviceChangedProblem);
        try
        {
            track.Source.Start();
        }
        catch (Exception ex)
        {
            logger.LogWarning("The {Speaker} audio device could not start: {Error}", track.Source.Speaker, ex.GetType().Name);
            _problem = DeviceProblem;
            _tracks.Remove(track);
            track.Stream.Dispose();
            track.Source.Dispose();
        }
    }

    private void Tell(string problem)
    {
        if (State is not (MeetingState.Starting or MeetingState.Recording))
            return;
        _problem = problem;
        Notice?.Invoke(problem);
        Raise();
    }

    private async Task PumpAsync()
    {
        var reader = _audio!.Reader;
        var shownSecond = 0;
        var waiting = reader.WaitToReadAsync().AsTask();
        while (true)
        {
            while (reader.TryRead(out var item))
                Feed(item.Track, item.Samples);
            if (waiting.IsCompleted)
            {
                if (!await waiting)
                    return;
                waiting = reader.WaitToReadAsync().AsTask();
                continue;
            }

            // Loopback capture sends nothing while the computer is silent; feed silence so sentences can end.
            var elapsed = clock.GetElapsedTime(_startStamp).TotalSeconds;
            foreach (var track in _tracks)
            {
                var gap = elapsed - 0.2 - track.Seconds;
                if (gap <= 0.3)
                    continue;
                Feed(track, new float[(int)(Math.Min(gap, MaxSilenceFill) * track.Source.SampleRate)]);
                if (gap > MaxSilenceFill)
                    track.Seconds = elapsed - 0.2;
            }
            if ((int)elapsed != shownSecond)
            {
                shownSecond = (int)elapsed;
                Raise();
            }

            await Task.WhenAny(waiting, Task.Delay(100));
        }
    }

    private void Feed(Track track, float[] samples)
    {
        if (samples.Length == 0)
            return;
        try
        {
            var result = track.Stream.Accept(samples);
            track.Seconds += (double)samples.Length / track.Source.SampleRate;
            if (result.Text.Length > 0)
                track.SentenceStart ??= TimeSpan.FromSeconds(track.Seconds);
            if (result.Final)
            {
                Commit(track, result.Text);
                return;
            }

            if (result.Text.Length == 0)
                return;
            lock (_gate)
            {
                if (_partials.GetValueOrDefault(track.Source.Speaker) == result.Text)
                    return;
                _partials[track.Source.Speaker] = result.Text;
            }

            Raise();
        }
        catch (Exception ex)
        {
            logger.LogError(ex, "Speech recognition failed");
            _problem = RecognizeProblem;
        }
    }

    private void Commit(Track track, string text)
    {
        var at = track.SentenceStart ?? TimeSpan.FromSeconds(track.Seconds);
        track.SentenceStart = null;
        var line = new TranscriptLine(at, track.Source.Speaker, text);
        // Written before it is published: a line that can be seen is already in the file.
        if (text.Length > 0)
            Write(() => File.AppendAllText(_path, MeetingDocument.Line(line, _labels!) + "\n"));

        bool had;
        lock (_gate)
        {
            had = _partials.Remove(track.Source.Speaker);
            if (text.Length > 0)
                _lines.Add(line);
        }

        if (had || text.Length > 0)
            Raise();
    }

    private void CreateFile()
    {
        Directory.CreateDirectory(paths.MeetingsDirectory);
        _path = MeetingDocument.UniquePath(paths.MeetingsDirectory, MeetingDocument.FileName(_started, _title));
        File.WriteAllText(_path, MeetingDocument.Header(_title, _started, _labels!) + "\n", Encoding.UTF8);
    }

    // The file written line by line stays as it is when the rewrite fails. OneDrive or a virus scanner can hold
    // it for a moment; if it stays held, the finished notes go to a second file next to it.
    private async Task<bool> SaveFinalAsync(IReadOnlyList<TranscriptLine> lines, TimeSpan? notCovered)
    {
        try
        {
            var temp = _path + ".tmp";
            await File.WriteAllTextAsync(temp,
                MeetingDocument.Render(_title, _started, _duration, Summary, notCovered, lines, _labels!), Encoding.UTF8);
            for (var attempt = 0; attempt < 3; attempt++)
            {
                try
                {
                    File.Move(temp, _path, overwrite: true);
                    return true;
                }
                catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
                {
                    await Task.Delay(200);
                }
            }

            var other = MeetingDocument.UniquePath(Path.GetDirectoryName(_path)!, Path.GetFileName(_path));
            File.Move(temp, other);
            _path = other;
            return true;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            logger.LogWarning("The meeting notes could not be written: {Error}", ex.GetType().Name);
            _problem = WriteProblem;
            return false;
        }
    }

    private void Write(Action write)
    {
        try
        {
            write();
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            logger.LogWarning("The meeting notes could not be written: {Error}", ex.GetType().Name);
            _problem = WriteProblem;
        }
    }

    private StartResult Abort(StartResult result, string problem)
    {
        foreach (var track in _tracks)
            Quietly(track.Source.Stop);
        Release();
        _problem = problem;
        State = MeetingState.Idle;
        Raise();
        return result;
    }

    private void Release()
    {
        foreach (var track in _tracks)
        {
            Quietly(track.Stream.Dispose);
            Quietly(track.Source.Dispose);
        }

        _tracks = [];
        if (_recognizer is not null)
            Quietly(_recognizer.Dispose);
        _recognizer = null;
    }

    private void Quietly(Action action)
    {
        try
        {
            action();
        }
        catch (Exception ex)
        {
            logger.LogWarning("Releasing the recording failed: {Error}", ex.GetType().Name);
        }
    }

    private void Raise() => Changed?.Invoke(this, EventArgs.Empty);
}
