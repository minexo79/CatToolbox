using System.IO;
using System.Collections.ObjectModel;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Microsoft.Extensions.Logging;
using CatToolBox.App.Localization;
using CatToolBox.Core.Abstractions;
using CatToolBox.Core.Photos;

namespace CatToolBox.App.ViewModels.Photos;

/// <summary>One labelled value under the large picture.</summary>
public sealed record InfoField(string Label, string Value);

/// <summary>One picture of a burst.</summary>
public sealed partial class ReviewItem : ObservableObject
{
    public ReviewItem(string path, bool suggested, bool blurry, bool chosen)
    {
        Path = path;
        IsMissing = !File.Exists(path);
        IsSuggested = suggested;
        IsBlurry = blurry;
        _isChecked = chosen && !IsMissing;
    }

    public string Path { get; }
    public string Name => System.IO.Path.GetFileName(Path);
    public bool IsSuggested { get; }
    public bool IsBlurry { get; }

    /// <summary>Moved away by something else since the analysis; it cannot be ticked.</summary>
    public bool IsMissing { get; }

    /// <summary>The first shot of its burst: the strip leaves a gap before it.</summary>
    public bool IsGroupStart { get; init; }

    /// <summary>Ticked: this one stays.</summary>
    [ObservableProperty]
    private bool _isChecked;

    /// <summary>Will move to _待刪除 on confirmation.</summary>
    [ObservableProperty]
    private bool _isRemoving;

    /// <summary>Shown faded: another shot of its burst was picked over it.</summary>
    [ObservableProperty]
    private bool _isDimmed;
}

/// <summary>One burst. The suggested shot comes first.</summary>
public sealed class ReviewGroup : ObservableObject
{
    private readonly DateTime? _taken;

    public ReviewGroup(IReadOnlyList<ReviewItem> items, DateTime? taken)
    {
        Items = items;
        _taken = taken;
    }

    public IReadOnlyList<ReviewItem> Items { get; }

    public string Header => Translator.Instance.Get("Photo.Review.GroupHeader", _taken?.ToString("yyyy/MM/dd HH:mm:ss") ?? "", Items.Count);

    private bool HasPick => Items.Any(i => i.IsChecked);

    /// <summary>Nothing is ticked, so confirming moves the whole burst.</summary>
    public bool RemovesAll => !HasPick && Items.Any(i => !i.IsMissing);

    /// <summary>The shot "tick the suggested ones" would tick; none once the user has picked, or with no suggestion.</summary>
    public ReviewItem? Suggestion => HasPick ? null : Items.FirstOrDefault(i => i.IsSuggested && !i.IsMissing);

    public void Update()
    {
        var picked = HasPick;
        foreach (var item in Items)
        {
            item.IsRemoving = !item.IsChecked && !item.IsMissing;
            // Without a pick the shots are still to be judged, so they stay bright.
            item.IsDimmed = picked && item.IsRemoving;
        }

        OnPropertyChanged(nameof(RemovesAll));
    }

    public void Relabel() => OnPropertyChanged(nameof(Header));
}

/// <summary>
/// The review of the bursts: one shot large, every shot of every burst in a strip under it. The user ticks what to keep; confirming moves every unticked shot
/// of every listed burst to _待刪除, so a burst without a tick goes as a whole. Photos outside a burst and videos are
/// never listed. Ticks are saved at once, so closing the app loses nothing.
/// </summary>
public sealed partial class ReviewViewModel : ObservableObject
{
    private readonly ISettingsService _settings;
    private readonly PhotoAnalysisService _analysis;
    private readonly PhotoRemovalService _removal;
    private readonly IPhotoRepository _repository;
    private readonly ILogger? _logger;
    private readonly IPhotoInfoReader? _reader;
    private PhotoInfo? _shownInfo;
    private LocalizedText? _result;

    public ReviewViewModel(ISettingsService settings, PhotoAnalysisService analysis, PhotoRemovalService removal, IPhotoRepository repository,
        ILogger<ReviewViewModel>? logger = null, IPhotoInfoReader? info = null)
    {
        _reader = info;
        _logger = logger;
        _settings = settings;
        _analysis = analysis;
        _removal = removal;
        _repository = repository;
        Translator.Instance.LanguageChanged += (_, _) =>
        {
            foreach (var group in Groups)
                group.Relabel();
            ShowInfo(_shownInfo);
            RaiseTexts();
        };
    }

    public ObservableCollection<ReviewGroup> Groups { get; } = [];

    /// <summary>The shots of all bursts in a row, as the strip shows them.</summary>
    public ObservableCollection<ReviewItem> Strip { get; } = [];

    /// <summary>The shot shown large; E keeps it.</summary>
    [ObservableProperty]
    private ReviewItem? _current;

    /// <summary>What the file of <see cref="Current"/> says about itself.</summary>
    [ObservableProperty]
    private IReadOnlyList<InfoField> _info = [];

    /// <summary>When the shown shot was taken, for the card over the picture.</summary>
    public string TakenText => _shownInfo?.Taken ?? "";

    /// <summary>ISO, shutter, aperture and focal length on one line; what the file does not say is left out.</summary>
    public string ShotLine => _shownInfo is not { } info ? "" : string.Join(" · ", new[]
    {
        info.Iso.Length > 0 ? $"ISO {info.Iso}" : "", info.Shutter, info.Aperture, info.FocalLength,
    }.Where(part => part.Length > 0));

    /// <summary>The reading of the information of <see cref="Current"/>, for whoever needs to wait for it.</summary>
    public Task Capturing { get; private set; } = Task.CompletedTask;

    public ReviewGroup? CurrentGroup => Groups.FirstOrDefault(g => g.Items.Contains(Current!));
    public string PositionText => Current is { } shown ? $"{Strip.IndexOf(shown) + 1} / {Strip.Count}" : "";

    partial void OnCurrentChanged(ReviewItem? value)
    {
        OnPropertyChanged(nameof(CurrentGroup));
        OnPropertyChanged(nameof(PositionText));
        ToggleCurrentCommand.NotifyCanExecuteChanged();
        Capturing = ShowCaptureAsync(value);
    }

    private async Task ShowCaptureAsync(ReviewItem? item)
    {
        ShowInfo(null);
        if (_reader is null || item is null || item.IsMissing)
            return;
        var info = await Task.Run(() => _reader.Read(item.Path));
        if (ReferenceEquals(item, Current))   // the user may have moved on while it was read
            ShowInfo(info);
    }

    // Every field is listed, with a dash for what the file does not say, so the panel does not jump from shot to shot.
    private void ShowInfo(PhotoInfo? info)
    {
        _shownInfo = info;
        OnPropertyChanged(nameof(TakenText));
        OnPropertyChanged(nameof(ShotLine));
        InfoField Field(string key, string value) => new(Translator.Instance.Get($"Photo.Info.{key}"), value.Length > 0 ? value : "—");
        Info = info is null ? [] :
        [
            Field("Taken", info.Taken), Field("Iso", info.Iso), Field("Shutter", info.Shutter),
            Field("Aperture", info.Aperture), Field("Focal", info.FocalLength),
        ];
    }

    private bool CanToggleCurrent => Free && !IsConfirming && Current is { IsMissing: false };

    // E on one shot must count while the last one is still being saved.
    [RelayCommand(CanExecute = nameof(CanToggleCurrent), AllowConcurrentExecutions = true)]
    private Task ToggleCurrent() => TickAsync([Current!], !Current!.IsChecked);

    [RelayCommand]
    private void Next() => Step(1);

    [RelayCommand]
    private void Previous() => Step(-1);

    private void Step(int by)
    {
        if (Strip.Count == 0)
            return;
        var at = Current is { } shown ? Strip.IndexOf(shown) : -1;
        Current = Strip[Math.Clamp(at + by, 0, Strip.Count - 1)];
    }

    // The strip follows the bursts; the shown shot stays if it is still there, else the one now in its place.
    private void FillStrip()
    {
        var path = Current?.Path;
        var at = Current is { } shown ? Strip.IndexOf(shown) : 0;
        Strip.Clear();
        foreach (var item in AllItems)
            Strip.Add(item);
        Current = Strip.FirstOrDefault(i => i.Path == path) ?? (Strip.Count > 0 ? Strip[Math.Clamp(at, 0, Strip.Count - 1)] : null);
        OnPropertyChanged(nameof(PositionText));
    }

    /// <summary>File names listed in the confirmation.</summary>
    public ObservableCollection<string> MarkedNames { get; } = [];

    [ObservableProperty]
    private bool _isConfirming;

    partial void OnIsConfirmingChanged(bool value) => ToggleCurrentCommand.NotifyCanExecuteChanged();

    /// <summary>Set by the page while it archives, undoes or imports: files are moving, so nothing is marked or removed.</summary>
    [ObservableProperty]
    private bool _isBlocked;

    /// <summary>Files or many marks are being written; the page waits for it.</summary>
    [ObservableProperty]
    private bool _isWorking;

    partial void OnIsBlockedChanged(bool value) => NotifyCommands();

    partial void OnIsWorkingChanged(bool value) => NotifyCommands();

    private bool Free => !IsBlocked && !IsWorking;
    private bool CanConfirm => RemoveCount > 0 && Free;
    private bool CanClear => KeptCount > 0 && Free;
    private bool CanKeepSuggested => HasExtras && Free;

    private IEnumerable<ReviewItem> AllItems => Groups.SelectMany(g => g.Items);
    private IEnumerable<ReviewItem> Suggestions => Groups.Select(g => g.Suggestion).OfType<ReviewItem>();

    public bool HasGroups => Groups.Count > 0;
    public int KeptCount => AllItems.Count(i => i.IsChecked);
    public int RemoveCount => AllItems.Count(i => i.IsRemoving);
    /// <summary>What would move after ticking the suggested shots; zero when there is none to tick.</summary>
    public int ExtraCount => Suggestions.Count() is > 0 and var ticks ? RemoveCount - ticks : 0;
    public bool HasExtras => ExtraCount > 0;
    public int WholeGroupCount => Groups.Count(g => g.RemovesAll);
    public bool HasWholeGroups => WholeGroupCount > 0;
    public string SelectedText => Translator.Instance.Get("Photo.Review.Selected", KeptCount, RemoveCount);
    public string ExtrasText => Translator.Instance.Get("Photo.Review.KeepSuggested", ExtraCount);
    public string WholeGroupsText => Translator.Instance.Get("Photo.Review.WholeGroups", WholeGroupCount);
    public string ResultText => _result?.Text ?? "";

    public async Task LoadAsync()
    {
        var settings = _settings.Current.Photos;
        // Off the UI thread: SQLite works synchronously and every file is looked at.
        var rows = await Task.Run(async () => (await _analysis.GroupsAsync(settings))
            .Select(group => new ReviewGroup(group.Paths
                .OrderByDescending(p => p == group.Suggested)   // stable: the rest stay in time order
                .Select((p, n) => new ReviewItem(p, p == group.Suggested, group.Blurry.Contains(p), group.Chosen.Contains(p)) { IsGroupStart = n == 0 })
                .ToList(), group.Taken))
            .ToList());
        IsConfirming = false;
        Groups.Clear();
        foreach (var row in rows)
            Groups.Add(row);
        FillStrip();
        RaiseTexts();
    }

    private void RaiseTexts()
    {
        foreach (var group in Groups)
            group.Update();
        OnPropertyChanged(string.Empty);   // every count and text depends on the ticks
        NotifyCommands();
    }

    private void NotifyCommands()
    {
        foreach (var command in new IRelayCommand[]
                 {
                     ToggleKeepCommand, ClearSelectionCommand, KeepSuggestedCommand, KeepGroupCommand, AskConfirmCommand,
                     ConfirmCommand, UndoRemovalCommand, ToggleCurrentCommand,
                 })
            command.NotifyCanExecuteChanged();
    }

    // The screen first, then one write for all of them.
    private async Task TickAsync(IEnumerable<ReviewItem> items, bool keep)
    {
        var changed = items.Where(i => !i.IsMissing).ToList();
        foreach (var item in changed)
            item.IsChecked = keep;

        RaiseTexts();
        var paths = changed.Select(i => i.Path).ToList();
        await (_saving = SaveAfterAsync(_saving, paths, keep ? PhotoMark.Chosen : PhotoMark.Keep));
    }

    // One write at a time, in the order the keys were pressed.
    private Task _saving = Task.CompletedTask;

    private async Task SaveAfterAsync(Task previous, List<string> paths, PhotoMark mark)
    {
        await previous.ConfigureAwait(ConfigureAwaitOptions.SuppressThrowing);
        await Task.Run(() => _repository.SetMarksAsync(paths, mark));
    }

    [RelayCommand(CanExecute = nameof(Free))]
    private Task ToggleKeep(ReviewItem item) => TickAsync([item], !item.IsChecked);

    [RelayCommand(CanExecute = nameof(CanClear))]
    private Task ClearSelection() => WorkAsync(() => TickAsync(AllItems, false));

    /// <summary>Ticks the suggested shot of every burst not picked yet, then shows the same confirmation as usual.</summary>
    [RelayCommand(CanExecute = nameof(CanKeepSuggested))]
    private Task KeepSuggested() => WorkAsync(async () =>
    {
        await TickAsync(Suggestions.ToList(), true);
        await ListMarkedAsync();
    });

    /// <summary>Keeps every shot of one burst and takes it off the list. No file moves.</summary>
    [RelayCommand(CanExecute = nameof(Free))]
    private Task KeepGroup(ReviewGroup group) => WorkAsync(async () =>
    {
        await TickAsync(group.Items, false);
        var paths = group.Items.Select(i => i.Path).ToList();
        var settings = _settings.Current.Photos;
        var summary = await Task.Run(() => _removal.ConfirmAsync(paths, [], settings));
        _result = summary.ErrorKey is { } error ? new(error) : null;
        if (summary.ErrorKey is null)
        {
            Groups.Remove(group);
            FillStrip();
        }
        RaiseTexts();
    });

    [RelayCommand(CanExecute = nameof(CanConfirm))]
    private Task AskConfirm() => WorkAsync(ListMarkedAsync);

    // Every file that will move, so a RAW or sidecar never goes unannounced.
    private async Task ListMarkedAsync()
    {
        var settings = _settings.Current.Photos;
        var doomed = AllItems.Where(i => i.IsRemoving).Select(i => i.Path).ToList();
        var names = await Task.Run(() =>
        {
            var unitOf = PhotoRemovalService.UnitFinder(settings);
            return doomed
                .SelectMany(path => unitOf(path)?.Files.Select(f => f.Path) ?? [path])
                .Select(file => Path.GetRelativePath(settings.OutputFolder is "" ? Path.GetDirectoryName(file)! : settings.OutputFolder, file))
                .ToList();
        });
        MarkedNames.Clear();
        foreach (var name in names)
            MarkedNames.Add(name);
        IsConfirming = true;
    }

    [RelayCommand]
    private void CancelConfirm() => IsConfirming = false;

    [RelayCommand(CanExecute = nameof(CanConfirm))]
    private Task Confirm() => WorkAsync(async () =>
    {
        var items = AllItems.ToList();
        var paths = items.Select(i => i.Path).ToList();
        var delete = items.Where(i => i.IsRemoving).Select(i => i.Path).ToList();
        var settings = _settings.Current.Photos;
        IsConfirming = false;
        // Remembered first, so a file that cannot be moved is offered again.
        await Task.Run(() => _repository.SetMarksAsync(delete, PhotoMark.Delete));
        var summary = await Task.Run(() => _removal.ConfirmAsync(paths, delete, settings));
        if (summary.ErrorKey is { } error)
        {
            _result = new(error);
            RaiseTexts();
            return;
        }

        _result = summary.Failed.Count > 0
            ? new("Photo.Review.RemovedWithFailures", summary.Removed, string.Join(", ", summary.Failed.Select(Path.GetFileName)))
            : summary.Missing.Count > 0
                ? new("Photo.Review.RemovedWithMissing", summary.Removed, summary.Missing.Count)
                : new("Photo.Review.Removed", summary.Removed);
        await LoadAsync();
    });

    [RelayCommand(CanExecute = nameof(Free))]
    private Task UndoRemoval() => WorkAsync(async () =>
    {
        var outcomes = await Task.Run(() => _removal.UndoLastAsync());
        _result = outcomes.Count == 0 ? new("Photo.Review.NothingToUndo")
            : outcomes.All(o => o.Success) ? new("Photo.Review.Restored", outcomes.Count)
            : new("Photo.Review.RestoreFailed", outcomes.Count(o => !o.Success));
        await LoadAsync();
    });

    // A failure is shown and logged, never silent.
    private async Task WorkAsync(Func<Task> action)
    {
        IsWorking = true;
        try
        {
            await action();
        }
        catch (Exception ex)
        {
            _logger?.LogError(ex, "Photo review action failed");
            _result = new("Photo.Status.Failed", ex.Message);
            RaiseTexts();
        }
        finally
        {
            IsWorking = false;
        }
    }
}
