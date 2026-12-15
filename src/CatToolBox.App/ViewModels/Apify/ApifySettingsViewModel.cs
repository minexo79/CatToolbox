using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using CatToolBox.App.Apify;
using CatToolBox.App.Localization;
using CatToolBox.Core.Abstractions;
using CatToolBox.Core.Apify;

namespace CatToolBox.App.ViewModels.Apify;

/// <summary>
/// The settings tab of the post-alert tool. Like the app settings page there is no Save button:
///   user changes a control → property setter → <see cref="Persist"/> → IApifySettingsStore.Update (clamps and
///   cleans, writes the file) → the screen shows the stored values.
/// Showing stored values never writes (guarded by <c>_loading</c>). The token is write-only: it is never read back
/// into the screen.
/// </summary>
public sealed partial class ApifySettingsViewModel : ObservableObject
{
    private readonly IApifySettingsStore _settings;
    private readonly IPostStore _store;
    private readonly ApifyNotifier _notifier;
    private readonly ActivityLog _log;
    private readonly IFolderOpener _folders;
    private readonly IAppPaths _paths;
    private bool _loading;

    [ObservableProperty] private ApifySourceKind _sourceKind;
    [ObservableProperty] private string _sourceId = "";
    [ObservableProperty] private int _pollIntervalMinutes;
    [ObservableProperty] private int _runsToCheck;
    [ObservableProperty] private string _keywordsText = "";
    [ObservableProperty] private string _excludeKeywordsText = "";
    [ObservableProperty] private bool _autoStartPolling;
    [ObservableProperty] private bool _notificationsEnabled;
    [ObservableProperty] private string _titleTemplate = "";
    [ObservableProperty] private string _bodyTemplate = "";
    [ObservableProperty] private bool _hasToken;

    public ApifySettingsViewModel(
        IApifySettingsStore settings, IPostStore store, ApifyNotifier notifier, ActivityLog log, IFolderOpener folders, IAppPaths paths)
    {
        _settings = settings;
        _store = store;
        _notifier = notifier;
        _log = log;
        _folders = folders;
        _paths = paths;

        HasToken = settings.Token.Length > 0;
        Show(settings.Current);
        // Default templates follow the language.
        Translator.Instance.LanguageChanged += (_, _) => Show(_settings.Current);
    }

    public IReadOnlyList<ApifySourceKind> SourceKinds { get; } = Enum.GetValues<ApifySourceKind>();

    /// <summary>Stores a typed token. A blank value keeps the stored one.</summary>
    public void SaveToken(string token)
    {
        if (string.IsNullOrWhiteSpace(token))
            return;
        _settings.SetToken(token.Trim());
        HasToken = true;
    }

    partial void OnSourceKindChanged(ApifySourceKind value) => Persist();
    partial void OnSourceIdChanged(string value) => Persist();
    partial void OnPollIntervalMinutesChanged(int value) => Persist();
    partial void OnRunsToCheckChanged(int value) => Persist();
    partial void OnKeywordsTextChanged(string value) => Persist();
    partial void OnExcludeKeywordsTextChanged(string value) => Persist();
    partial void OnAutoStartPollingChanged(bool value) => Persist();
    partial void OnNotificationsEnabledChanged(bool value) => Persist();
    partial void OnTitleTemplateChanged(string value) => Persist();
    partial void OnBodyTemplateChanged(string value) => Persist();

    [RelayCommand]
    private void TestNotification() => _notifier.SendTest();

    [RelayCommand]
    private void OpenFolder() => _folders.Open(_paths.ApifyDirectory);

    [RelayCommand]
    private void ResetSeen()
    {
        _store.ClearSeen();
        _store.Save();
        _log.Add(Translator.Instance.Get("Apify.Log.SeenReset"));
    }

    private void Persist()
    {
        if (_loading)
            return;

        _settings.Update(_settings.Current with
        {
            SourceKind = SourceKind,
            SourceId = SourceId,
            PollIntervalMinutes = PollIntervalMinutes,
            RunsToCheck = RunsToCheck,
            Keywords = Lines(KeywordsText),
            ExcludeKeywords = Lines(ExcludeKeywordsText),
            AutoStartPolling = AutoStartPolling,
            NotificationsEnabled = NotificationsEnabled,
            NotificationTitleTemplate = TitleTemplate,
            NotificationBodyTemplate = BodyTemplate,
        });
        Show(_settings.Current);
    }

    private void Show(ApifySettings s)
    {
        _loading = true;
        try
        {
            SourceKind = s.SourceKind;
            SourceId = s.SourceId;
            PollIntervalMinutes = s.PollIntervalMinutes;
            RunsToCheck = s.RunsToCheck;
            KeywordsText = string.Join(Environment.NewLine, s.Keywords);
            ExcludeKeywordsText = string.Join(Environment.NewLine, s.ExcludeKeywords);
            AutoStartPolling = s.AutoStartPolling;
            NotificationsEnabled = s.NotificationsEnabled;
            TitleTemplate = ApifyText.TitleTemplate(s.NotificationTitleTemplate);
            BodyTemplate = ApifyText.BodyTemplate(s.NotificationBodyTemplate);
        }
        finally
        {
            _loading = false;
        }
    }

    private static string[] Lines(string text) => text.Split('\n', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
}
