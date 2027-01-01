using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using CatToolBox.UI.Theming;
using CatToolBox.App.Localization;
using CatToolBox.Core.Abstractions;

namespace CatToolBox.App.ViewModels;

/// <summary>
/// Edits <see cref="AppSettings"/>: language, notifications, tray. It also still carries the sync controls
///
/// There is no Save button: every change is applied and written to settings.json right away.
///   user changes a control → property setter → (language only: Translator switches) → <see cref="Persist"/>
///   → ISettingsService.Update (clamps out-of-range values, writes the file) → the screen shows the corrected values.
/// Loading the screen from the stored settings never writes anything (guarded by <c>_loading</c>).
/// 沒有儲存按鈕：每次變更立即套用並寫入 settings.json；載入畫面本身不寫檔。
/// </summary>
public sealed partial class SettingsViewModel(ISettingsService settings) : ViewModelBase
{
    private bool _loading;


    [ObservableProperty] private string _language = AppLanguages.Default;
    [ObservableProperty] private AppTheme _theme = AppTheme.System;
    [ObservableProperty] private string _accentColor = AccentColors.Default;
    [ObservableProperty] private TodoLayout _todoLayout = TodoLayout.Cards;
    [ObservableProperty] private CatBreed _catBreed = CatBreed.Orange;
    [ObservableProperty] private int _toastSeconds = 6;
    [ObservableProperty] private bool _closeToTray = true;
    [ObservableProperty] private bool _showFloatingButton;
    [ObservableProperty] private bool _checkForUpdates = true;
    [ObservableProperty] private int _monitorFontSize = 13;
    [ObservableProperty] private int _consoleFontSize = 13;

    public IReadOnlyList<AccentSwatch> Accents { get; } = [.. AccentPalette.All.Select(a => new AccentSwatch(a))];

    /// <summary>The sidebar button: the opposite of what is on screen now, whatever the setting says.</summary>
    [RelayCommand]
    private void ToggleTheme() => Store(s => s with { Theme = ThemeManager.Current == UiTheme.Light ? AppTheme.Dark : AppTheme.Light });

    [RelayCommand]
    private void SelectAccent(string key) => Store(s => s with { AccentColor = key });

    // Writes one value over what is stored, so it is safe before this page has been loaded.
    private void Store(Func<AppSettings, AppSettings> change)
    {
        settings.Update(change(settings.Current));
        ShowSettings(settings.Current);
    }

    public void Load()
    {
        ShowSettings(settings.Current);
    }

    partial void OnLanguageChanged(string value)
    {
        if (_loading || value == Translator.Instance.Language)
            return;

        Translator.Instance.SetLanguage(value);   // every {l:Tr} text relabels at once
        Persist();
    }

    partial void OnThemeChanged(AppTheme value) => Persist();
    partial void OnTodoLayoutChanged(TodoLayout value) => Persist();
    partial void OnCatBreedChanged(CatBreed value) => Persist();
    partial void OnToastSecondsChanged(int value) => Persist();
    partial void OnCloseToTrayChanged(bool value) => Persist();
    partial void OnShowFloatingButtonChanged(bool value) => Persist();
    partial void OnCheckForUpdatesChanged(bool value) => Persist();
    partial void OnMonitorFontSizeChanged(int value) => Persist();
    partial void OnConsoleFontSizeChanged(int value) => Persist();

    /// <summary>Writes the current values and shows back what was actually stored (e.g. a clamped number).</summary>
    private void Persist()
    {
        if (_loading)
            return;

        settings.Update(settings.Current with
        {
            Language = Language,
            Theme = Theme,
            AccentColor = AccentColor,
            TodoLayout = TodoLayout,
            CatBreed = CatBreed,
            ToastSeconds = ToastSeconds,
            CloseToTray = CloseToTray,
            ShowFloatingButton = ShowFloatingButton,
            CheckForUpdates = CheckForUpdates,
            Terminals = settings.Current.Terminals with { MonitorFontSize = MonitorFontSize, ConsoleFontSize = ConsoleFontSize },
        });
        ShowSettings(settings.Current);
    }

    private void ShowSettings(AppSettings s)
    {
        _loading = true;
        try
        {
            Language = s.Language;
            TodoLayout = s.TodoLayout;
            Theme = s.Theme;
            AccentColor = s.AccentColor;
            foreach (var swatch in Accents)
                swatch.IsSelected = swatch.Key == s.AccentColor;
            CatBreed = s.CatBreed;
            ToastSeconds = s.ToastSeconds;
            CloseToTray = s.CloseToTray;
            ShowFloatingButton = s.ShowFloatingButton;
            CheckForUpdates = s.CheckForUpdates;
            MonitorFontSize = s.Terminals.MonitorFontSize;
            ConsoleFontSize = s.Terminals.ConsoleFontSize;
        }
        finally
        {
            _loading = false;
        }
    }
}
