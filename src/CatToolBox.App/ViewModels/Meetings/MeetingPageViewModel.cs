using System.Collections.ObjectModel;
using System.IO;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using CatToolBox.App.Apify;
using CatToolBox.App.Localization;
using CatToolBox.App.Services;
using CatToolBox.Core.Abstractions;
using CatToolBox.Core.Meetings;

namespace CatToolBox.App.ViewModels.Meetings;

/// <summary>One saved meeting in the list.</summary>
public sealed record MeetingCard(string Path, string Title, string Started, string Duration, string Preview);

/// <summary>
/// The meeting page. It only mirrors <see cref="MeetingSession"/>, which the tray menu drives too:
/// session changed (any thread) → UI thread → <see cref="Refresh"/>.
/// </summary>
public sealed partial class MeetingPageViewModel : ObservableObject
{
    private readonly MeetingSession _session;
    private readonly ISpeechModelStore _models;
    private readonly IFolderOpener _folders;
    private readonly IAppPaths _paths;
    private readonly ISettingsService _settings;
    private readonly ILlmClientFactory _llms;
    private readonly IAudioMonitor _audio;
    private TranscriptLine? _first;
    private MeetingState _state;
    private string _downloadError = "";

    [ObservableProperty] private string _title = "";
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(IsIdle))]
    private bool _isRecording;

    public bool IsIdle => !IsRecording;
    [ObservableProperty] private string _elapsedText = "00:00:00";
    [ObservableProperty] private string _summary = "";
    [ObservableProperty] private string _summaryTimeText = "";
    [ObservableProperty] private string _summaryHint = "";
    [ObservableProperty] private string _waitingText = "";
    [ObservableProperty] private bool _isWaiting;
    [ObservableProperty] private string _partialText = "";
    [ObservableProperty] private bool _needsModel;
    [ObservableProperty] private string _modelText = "";
    [ObservableProperty] private string _problemText = "";
    [ObservableProperty] private string _savedText = "";

    // Which of the four screens the right side shows.
    [ObservableProperty] private bool _showStart = true;
    [ObservableProperty] private bool _showLive;
    [ObservableProperty] private bool _showFinishing;
    [ObservableProperty] private bool _showResult;

    // The saved meeting on screen.
    [ObservableProperty] private MeetingCard? _selected;
    [ObservableProperty] private string _resultSummary = "";
    [ObservableProperty] private IReadOnlyList<string> _resultLines = [];
    [ObservableProperty] private string _resultMessage = "";
    [ObservableProperty] private string _resultProblem = "";
    [ObservableProperty] private bool _isResummarizing;

    // The audio tab.
    [ObservableProperty] private string _myDevice = "";
    [ObservableProperty] private string _othersDevice = "";
    [ObservableProperty] private double _myLevel;
    [ObservableProperty] private double _othersLevel;
    [ObservableProperty] private bool _muteMe;
    [ObservableProperty] private bool _muteOthers;

    public MeetingPageViewModel(MeetingSession session, ISpeechModelStore models, IUiDispatcher ui, IFolderOpener folders,
        IAppPaths paths, ISettingsService settings, ILlmClientFactory llms, IAudioMonitor audio)
    {
        _llms = llms;
        _audio = audio;
        _muteMe = audio.IsMuted(Speaker.Me);
        _muteOthers = audio.IsMuted(Speaker.Others);
        _session = session;
        _models = models;
        _folders = folders;
        _paths = paths;
        _settings = settings;

        _state = session.State;
        ShowModel();
        Refresh();
        LoadMeetings();
        session.Changed += (_, _) => ui.Post(Refresh);
        models.Changed += (_, _) => ui.Post(ShowModel);
        settings.Changed += (_, _) => ui.Post(Refresh);
        Translator.Instance.LanguageChanged += (_, _) =>
        {
            ShowModel();
            Refresh();
        };
    }

    /// <summary>The finished sentences; only ever appended to while a meeting runs.</summary>
    public ObservableCollection<string> Lines { get; } = [];

    /// <summary>The saved meetings, newest first.</summary>
    public ObservableCollection<MeetingCard> Meetings { get; } = [];

    public string ModelDirectory => _models.Directory;

    private bool CanStart => _session.State == MeetingState.Idle && _models.State == ModelState.Ready;
    private bool CanStop => _session.State == MeetingState.Recording;
    private bool CanDownload => _models.State == ModelState.Missing;

    [RelayCommand(CanExecute = nameof(CanStart))]
    private async Task StartAsync()
    {
        SavedText = "";
        Selected = null;
        await _session.StartAsync(Title, MeetingText.CurrentLabels(), MeetingText.SummaryLanguage(_settings.Current));
        Refresh();
    }

    [RelayCommand(CanExecute = nameof(CanStop))]
    private async Task StopAsync()
    {
        if (await _session.StopAsync() is { } result)
            SavedText = Translator.Instance.Get(result.Saved ? "Meeting.Saved" : "Meeting.SaveFailed", Path.GetFileName(result.FilePath));
        Refresh();
    }

    [RelayCommand(CanExecute = nameof(CanStop))]
    private Task SummarizeNowAsync() => _session.SummarizeNowAsync();

    [RelayCommand(CanExecute = nameof(CanDownload))]
    private async Task DownloadAsync()
    {
        _downloadError = "";
        try
        {
            await _models.DownloadAsync();
        }
        catch (OperationCanceledException)
        {
        }
        catch (Exception ex)
        {
            _downloadError = Translator.Instance.Get("Meeting.Model.Failed", ex.Message);
        }

        Refresh();
    }

    [RelayCommand]
    private void OpenFolder()
    {
        Directory.CreateDirectory(_paths.MeetingsDirectory);
        _folders.Open(_paths.MeetingsDirectory);
    }

    [RelayCommand]
    private void NewMeeting()
    {
        Selected = null;
        Title = "";
        SavedText = "";
    }

    /// <summary>Makes the summary of the meeting on screen again; the previous file stays as ".bak".</summary>
    [RelayCommand]
    private async Task ResummarizeAsync()
    {
        if (Selected is not { } card || IsResummarizing)
            return;
        if (_llms.Create(_settings.Current.Meeting) is not { } client)
        {
            ResultMessage = Translator.Instance.Get("Meeting.NoSummaryService");
            return;
        }

        IsResummarizing = true;
        ResultMessage = "";
        try
        {
            var text = await File.ReadAllTextAsync(card.Path);
            var labels = MeetingText.CurrentLabels();
            var progress = await new MeetingSummarizer(client, MeetingText.SummaryLanguage(_settings.Current), labels)
                .UpdateAsync("", SavedMeeting.Lines(text), default);
            SavedMeeting.Overwrite(card.Path, SavedMeeting.WithSummary(text, progress.Summary, labels));
            LoadMeetings();
            Selected = Meetings.FirstOrDefault(m => m.Path == card.Path);
        }
        catch (Exception ex)
        {
            ResultMessage = Translator.Instance.Get("Meeting.Resummarize.Failed", ex.Message);
        }
        finally
        {
            IsResummarizing = false;
        }
    }

    partial void OnSelectedChanged(MeetingCard? value)
    {
        ResultMessage = "";
        ResultSummary = "";
        ResultLines = [];
        if (value is not null && value.Path != _session.FilePath)
            SavedText = "";
        if (value is not null)
        {
            try
            {
                var text = File.ReadAllText(value.Path);
                ResultSummary = SavedMeeting.Read(text).Summary;
                var labels = MeetingText.CurrentLabels();
                ResultLines = [.. SavedMeeting.Lines(text).Select(l => $"{Clock(l.At)}  {Name(l.Speaker, labels)}：{l.Text}")];
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
            {
                ResultMessage = ex.Message;
            }
        }

        ShowScreen();
    }

    partial void OnMuteMeChanged(bool value) => _audio.SetMuted(Speaker.Me, value);
    partial void OnMuteOthersChanged(bool value) => _audio.SetMuted(Speaker.Others, value);

    /// <summary>The view calls this while the audio tab is on screen.</summary>
    public void RefreshAudio()
    {
        var none = Translator.Instance.Get("Meeting.Audio.NoDevice");
        MyDevice = _audio.DeviceName(Speaker.Me) ?? none;
        OthersDevice = _audio.DeviceName(Speaker.Others) ?? none;
        MyLevel = _audio.Level(Speaker.Me) * 100;
        OthersLevel = _audio.Level(Speaker.Others) * 100;
    }

    public void LoadMeetings()
    {
        var selected = Selected?.Path;
        var cards = new List<MeetingCard>();
        if (Directory.Exists(_paths.MeetingsDirectory))
        {
            // File names start with the date and time, so name order is time order.
            foreach (var path in Directory.GetFiles(_paths.MeetingsDirectory, "*.md").OrderDescending(StringComparer.Ordinal))
            {
                try
                {
                    var info = SavedMeeting.Read(File.ReadAllText(path));
                    cards.Add(new(path, info.Title, info.Started, info.Duration, info.Preview));
                }
                catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
                {
                }
            }
        }

        Meetings.Clear();
        foreach (var card in cards)
            Meetings.Add(card);
        Selected = Meetings.FirstOrDefault(m => m.Path == selected);
    }

    private void ShowScreen()
    {
        var state = _session.State;
        ShowFinishing = state == MeetingState.Stopping;
        ShowLive = state is MeetingState.Starting or MeetingState.Recording;
        ShowResult = state == MeetingState.Idle && Selected is not null;
        ShowStart = state == MeetingState.Idle && Selected is null;
        // What the session has to say is about the last meeting only.
        ResultProblem = Selected?.Path == _session.FilePath ? ProblemText : "";
    }

    private void Refresh()
    {
        var state = _session.State;
        IsRecording = state != MeetingState.Idle;
        var elapsed = _session.Elapsed;
        ElapsedText = $"{(int)elapsed.TotalHours:00}:{elapsed.Minutes:00}:{elapsed.Seconds:00}";
        Summary = _session.Summary;
        SummaryTimeText = _session.SummaryAt is { } at ? Translator.Instance.Get("Meeting.SummaryAt", at.ToString("HH:mm")) : "";
        SummaryHint = Hint(_settings.Current.Meeting);
        var waiting = state switch
        {
            MeetingState.Starting => "Meeting.Waiting.Starting",
            MeetingState.Stopping => "Meeting.Waiting.Stopping",
            _ => _session.IsSummarizing ? "Meeting.Waiting.Summarizing" : null,
        };
        WaitingText = waiting is null ? "" : Translator.Instance.Get(waiting);
        IsWaiting = waiting is not null;
        ProblemText = _session.Problem.Length > 0 ? Translator.Instance.Get(_session.Problem) : _downloadError;
        ShowLines();
        ShowScreen();

        if (state == _state)
            return;
        var finished = _state is MeetingState.Recording or MeetingState.Stopping && state == MeetingState.Idle;
        _state = state;
        if (finished)
        {
            LoadMeetings();
            Selected = Meetings.FirstOrDefault(m => m.Path == _session.FilePath);
        }
        if (state != MeetingState.Idle)
            SavedText = "";
        StartCommand.NotifyCanExecuteChanged();
        StopCommand.NotifyCanExecuteChanged();
        SummarizeNowCommand.NotifyCanExecuteChanged();
    }

    // Without a service and a model no summary is ever made, which would otherwise only show after the meeting.
    private static string Hint(MeetingSettings meeting)
    {
        if (meeting.Provider == LlmProvider.None)
            return Translator.Instance.Get("Meeting.NoSummaryService");
        var ready = meeting.Models.GetValueOrDefault(meeting.Provider, "").Length > 0
            && (meeting.Provider != LlmProvider.Custom || meeting.CustomBaseUrl.Length > 0);
        return ready ? "" : Translator.Instance.Get("Meeting.NoSummaryModel");
    }

    private void ShowLines()
    {
        var lines = _session.Lines;
        // A new meeting replaces the old transcript.
        if (lines.Count < Lines.Count || (Lines.Count > 0 && !ReferenceEquals(lines[0], _first)))
            Lines.Clear();
        if (lines.Count > Lines.Count)
        {
            var labels = MeetingText.CurrentLabels();
            _first = lines[0];
            for (var i = Lines.Count; i < lines.Count; i++)
                Lines.Add($"{Clock(lines[i].At)}  {Name(lines[i].Speaker, labels)}：{lines[i].Text}");
        }

        var current = MeetingText.CurrentLabels();
        PartialText = string.Join(Environment.NewLine,
            _session.Partials.OrderBy(p => p.Key).Select(p => $"{Name(p.Key, current)}：{p.Value}"));
    }

    private void ShowModel()
    {
        var state = _models.State;
        NeedsModel = state != ModelState.Ready;
        ModelText = state switch
        {
            ModelState.Ready => Translator.Instance.Get("Meeting.Model.Ready"),
            ModelState.Downloading => Translator.Instance.Get("Meeting.Model.Downloading", (int)Math.Round(_models.Progress * 100)),
            _ => Translator.Instance.Get("Meeting.Model.Missing", _models.DownloadBytes / 1_000_000),
        };
        StartCommand.NotifyCanExecuteChanged();
        DownloadCommand.NotifyCanExecuteChanged();
    }

    private static string Clock(TimeSpan time) => $"{(int)time.TotalHours:00}:{time.Minutes:00}:{time.Seconds:00}";

    private static string Name(Speaker speaker, MeetingLabels labels) => speaker == Speaker.Me ? labels.Me : labels.Others;
}
