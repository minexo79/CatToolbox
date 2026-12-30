using System.IO;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using CatToolBox.App.Apify;
using CatToolBox.App.Localization;
using CatToolBox.App.Services;
using CatToolBox.Core.Abstractions;
using CatToolBox.Core.Meetings;
using CatToolBox.Infrastructure.Meetings;

namespace CatToolBox.App.ViewModels.Meetings;

/// <summary>
/// The "meeting notes" settings tab: the speech model and the summarising service. Every change is saved at once.
/// API keys are write-only, one per service.
/// </summary>
public sealed partial class MeetingSettingsViewModel : ObservableObject
{
    private readonly ISettingsService _settings;
    private readonly ISecretStore _secrets;
    private readonly ILlmClientFactory _llms;
    private readonly ISpeechModelStore _models;
    private readonly MeetingSession _session;
    private readonly IFolderOpener _folders;
    private bool _loading;
    private bool _recording;

    [ObservableProperty] private LlmProvider _provider;
    [ObservableProperty] private string _baseUrl = "";
    [ObservableProperty] private string _model = "";
    [ObservableProperty] private IReadOnlyList<string> _availableModels = [];
    [ObservableProperty] private int _intervalMinutes;
    [ObservableProperty] private bool _hasProvider;
    [ObservableProperty] private bool _canEditBaseUrl;
    [ObservableProperty] private bool _hasKey;
    [ObservableProperty] private bool _sendsToCloud;
    [ObservableProperty] private string _testResult = "";
    [ObservableProperty] private string _modelStateText = "";
    [ObservableProperty] private string _modelError = "";
    [ObservableProperty] private int _downloadProgress;
    [ObservableProperty] private bool _isDownloading;

    public MeetingSettingsViewModel(ISettingsService settings, ISecretStore secrets, ILlmClientFactory llms,
        ISpeechModelStore models, MeetingSession session, IUiDispatcher ui, IFolderOpener folders)
    {
        _settings = settings;
        _secrets = secrets;
        _llms = llms;
        _models = models;
        _session = session;
        _folders = folders;
        _recording = session.State != MeetingState.Idle;

        Show();
        ShowModel();
        models.Changed += (_, _) => ui.Post(ShowModel);
        session.Changed += (_, _) => ui.Post(FollowSession);
        Translator.Instance.LanguageChanged += (_, _) => ShowModel();
    }

    private bool CanDownload => _models.State == ModelState.Missing;
    private bool CanDelete => _models.State == ModelState.Ready && !_recording;

    /// <summary>Stores a typed key for the chosen service. A blank value keeps the stored one.</summary>
    public void SetKey(string key)
    {
        if (string.IsNullOrWhiteSpace(key) || Provider == LlmProvider.None)
            return;
        _secrets.Set(LlmClientFactory.KeyName(Provider), key.Trim());
        HasKey = true;
    }

    partial void OnProviderChanged(LlmProvider value)
    {
        if (_loading)
            return;
        AvailableModels = [];
        TestResult = "";
        Save(m => m with { Provider = value });
    }

    partial void OnBaseUrlChanged(string value)
    {
        if (!_loading && Provider == LlmProvider.Custom)
            Save(m => m with { CustomBaseUrl = (value ?? "").Trim() });
    }

    partial void OnModelChanged(string value)
    {
        if (!_loading && Provider != LlmProvider.None)
            Save(m => m with { Models = new Dictionary<LlmProvider, string>(m.Models) { [Provider] = (value ?? "").Trim() } });
    }

    partial void OnIntervalMinutesChanged(int value)
    {
        if (!_loading)
            Save(m => m with { IntervalMinutes = value });
    }

    [RelayCommand(CanExecute = nameof(CanDownload))]
    private async Task DownloadAsync()
    {
        ModelError = "";
        try
        {
            await _models.DownloadAsync();
        }
        catch (OperationCanceledException)
        {
        }
        catch (Exception ex)
        {
            ModelError = Translator.Instance.Get("Meeting.Model.Failed", ex.Message);
        }
    }

    [RelayCommand]
    private void CancelDownload() => _models.Cancel();

    [RelayCommand(CanExecute = nameof(CanDelete))]
    private void DeleteModel()
    {
        ModelError = "";
        try
        {
            _models.Delete();
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            ModelError = Translator.Instance.Get("Meeting.Model.Failed", ex.Message);
        }
    }

    [RelayCommand]
    private void OpenModelFolder()
    {
        var folder = Path.GetDirectoryName(_models.Directory) is { Length: > 0 } parent && !Directory.Exists(_models.Directory)
            ? parent : _models.Directory;
        Directory.CreateDirectory(folder);
        _folders.Open(folder);
    }

    /// <summary>Asks the service for its model list, which also proves the address and the key work.</summary>
    [RelayCommand]
    private async Task TestConnectionAsync()
    {
        TestResult = Translator.Instance.Get("Meeting.Llm.Testing");
        try
        {
            if (_llms.CreateForListing(_settings.Current.Meeting) is not { } client)
            {
                TestResult = Translator.Instance.Get("Meeting.Llm.NoAddress");
                return;
            }

            var chosen = Model;
            var found = await client.ListModelsAsync(CancellationToken.None);
            AvailableModels = found;
            // Replacing the list can empty an editable box; put the chosen model back.
            Model = chosen;
            OnPropertyChanged(nameof(Model));
            TestResult = Translator.Instance.Get("Meeting.Llm.Ok", found.Count);
            if (Model.Length == 0)
                TestResult += " " + Translator.Instance.Get("Meeting.Llm.PickModel");
        }
        catch (Exception ex)
        {
            TestResult = Translator.Instance.Get("Meeting.Llm.Failed", ex.Message);
        }
    }

    private void Save(Func<MeetingSettings, MeetingSettings> change)
    {
        _settings.Update(_settings.Current with { Meeting = change(_settings.Current.Meeting).Normalize() });
        Show();
    }

    private void Show()
    {
        _loading = true;
        try
        {
            var meeting = _settings.Current.Meeting;
            var preset = meeting.Provider == LlmProvider.None ? null : LlmPresets.Get(meeting.Provider);
            Provider = meeting.Provider;
            HasProvider = preset is not null;
            CanEditBaseUrl = meeting.Provider == LlmProvider.Custom;
            BaseUrl = CanEditBaseUrl ? meeting.CustomBaseUrl : preset?.BaseUrl ?? "";
            Model = meeting.Models.GetValueOrDefault(meeting.Provider, "");
            IntervalMinutes = meeting.IntervalMinutes;
            HasKey = HasProvider && _secrets.Get(LlmClientFactory.KeyName(meeting.Provider)).Length > 0;
            SendsToCloud = preset is { IsLocal: false } && !(Uri.TryCreate(BaseUrl, UriKind.Absolute, out var uri) && uri.IsLoopback);
        }
        finally
        {
            _loading = false;
        }
    }

    private void ShowModel()
    {
        var state = _models.State;
        IsDownloading = state == ModelState.Downloading;
        DownloadProgress = (int)Math.Round(_models.Progress * 100);
        ModelStateText = state switch
        {
            ModelState.Ready => Translator.Instance.Get("Meeting.Model.Ready"),
            ModelState.Downloading => Translator.Instance.Get("Meeting.Model.Downloading", DownloadProgress),
            _ => Translator.Instance.Get("Meeting.Model.Missing", _models.DownloadBytes / 1_000_000),
        };
        DownloadCommand.NotifyCanExecuteChanged();
        DeleteModelCommand.NotifyCanExecuteChanged();
    }

    // The session raises Changed for every partial sentence; only starting and stopping matter here.
    private void FollowSession()
    {
        var recording = _session.State != MeetingState.Idle;
        if (recording == _recording)
            return;
        _recording = recording;
        DeleteModelCommand.NotifyCanExecuteChanged();
    }
}
