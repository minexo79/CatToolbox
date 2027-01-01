using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using CatToolBox.App.Localization;
using CatToolBox.App.Services;
using CatToolBox.Core.Abstractions;
using CatToolBox.Core.Photos;

namespace CatToolBox.App.ViewModels.Photos;

/// <summary>The photo organizer's tab of the settings page. Like the rest of that page, a change is saved at once.</summary>
public sealed partial class PhotoSettingsViewModel : ObservableObject
{
    private readonly ISettingsService _settings;
    private readonly IFolderPicker _picker;
    private bool _loading;

    public PhotoSettingsViewModel(ISettingsService settings, IFolderPicker picker)
    {
        _settings = settings;
        _picker = picker;
        Translator.Instance.LanguageChanged += (_, _) => OnPropertyChanged(nameof(Error));
    }

    [ObservableProperty] private string _stagingFolder = "";
    [ObservableProperty] private string _outputFolder = "";
    [ObservableProperty] private int _burstSeconds = 2;
    [ObservableProperty] private int _blurRatioPercent = 40;
    [ObservableProperty] private string _photoExtensions = "";
    [ObservableProperty] private string _videoExtensions = "";

    /// <summary>What is wrong with the two folders, once both are chosen; empty when they are fine.</summary>
    public string Error =>
        StagingFolder == "" || OutputFolder == "" || PhotoFolders.Check(_settings.Current.Photos) is not { } key
            ? ""
            : Translator.Instance.Get(key);

    public void Load() => Show(_settings.Current.Photos);

    partial void OnStagingFolderChanged(string value) => Persist();
    partial void OnOutputFolderChanged(string value) => Persist();
    partial void OnBurstSecondsChanged(int value) => Persist();
    partial void OnBlurRatioPercentChanged(int value) => Persist();
    partial void OnPhotoExtensionsChanged(string value) => Persist();
    partial void OnVideoExtensionsChanged(string value) => Persist();

    [RelayCommand]
    private void BrowseStaging() => StagingFolder = _picker.Pick(StagingFolder) ?? StagingFolder;

    [RelayCommand]
    private void BrowseOutput() => OutputFolder = _picker.Pick(OutputFolder) ?? OutputFolder;

    private void Persist()
    {
        if (_loading)
            return;

        _settings.Update(_settings.Current with
        {
            Photos = new PhotoSettings
            {
                StagingFolder = StagingFolder,
                OutputFolder = OutputFolder,
                BurstSeconds = BurstSeconds,
                BlurRatioPercent = BlurRatioPercent,
                PhotoExtensions = PhotoExtensions,
                VideoExtensions = VideoExtensions,
            },
        });
        Show(_settings.Current.Photos);
    }

    private void Show(PhotoSettings s)
    {
        _loading = true;
        try
        {
            StagingFolder = s.StagingFolder;
            OutputFolder = s.OutputFolder;
            BurstSeconds = s.BurstSeconds;
            BlurRatioPercent = s.BlurRatioPercent;
            PhotoExtensions = s.PhotoExtensions;
            VideoExtensions = s.VideoExtensions;
        }
        finally
        {
            _loading = false;
        }

        OnPropertyChanged(nameof(Error));
    }
}
