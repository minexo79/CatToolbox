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
    private TranscriptLine? _first;
    private MeetingState _state;
    private string _downloadError = "";

    [ObservableProperty] private string _title = "";
    [ObservableProperty] private bool _isRecording;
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

    public MeetingPageViewModel(MeetingSession session, ISpeechModelStore models, IUiDispatcher ui, IFolderOpener folders,
        IAppPaths paths, ISettingsService settings)
    {
        _session = session;
        _models = models;
        _folders = folders;
        _paths = paths;
        _settings = settings;

        _state = session.State;
        ShowModel();
        Refresh();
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

    private bool CanStart => _session.State == MeetingState.Idle && _models.State == ModelState.Ready;
    private bool CanStop => _session.State == MeetingState.Recording;
    private bool CanDownload => _models.State == ModelState.Missing;

    [RelayCommand(CanExecute = nameof(CanStart))]
    private async Task StartAsync()
    {
        SavedText = "";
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

        if (state == _state)
            return;
        _state = state;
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
        ModelText = state == ModelState.Downloading
            ? Translator.Instance.Get("Meeting.Model.Downloading", (int)Math.Round(_models.Progress * 100))
            : Translator.Instance.Get("Meeting.Model.Missing", _models.DownloadBytes / 1_000_000);
        StartCommand.NotifyCanExecuteChanged();
        DownloadCommand.NotifyCanExecuteChanged();
    }

    private static string Clock(TimeSpan time) => $"{(int)time.TotalHours:00}:{time.Minutes:00}:{time.Seconds:00}";

    private static string Name(Speaker speaker, MeetingLabels labels) => speaker == Speaker.Me ? labels.Me : labels.Others;
}
