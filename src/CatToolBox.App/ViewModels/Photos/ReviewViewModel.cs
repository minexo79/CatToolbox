using System.IO;
using System.Collections.ObjectModel;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Microsoft.Extensions.Logging;
using CatToolBox.App.Localization;
using CatToolBox.Core.Abstractions;
using CatToolBox.Core.Photos;

namespace CatToolBox.App.ViewModels.Photos;

/// <summary>One picture of a burst.</summary>
public sealed partial class ReviewItem : ObservableObject
{
    public ReviewItem(string path, bool suggested, bool blurry, PhotoMark mark)
    {
        Path = path;
        IsMissing = !File.Exists(path);
        IsSuggested = suggested;
        IsBlurry = blurry;
        _isChecked = mark == PhotoMark.Chosen && !IsMissing;
        IsPending = mark == PhotoMark.Delete && !IsMissing;
    }

    public string Path { get; }
    public string Name => System.IO.Path.GetFileName(Path);
    public bool IsSuggested { get; }
    public bool IsBlurry { get; }

    /// <summary>Moved away by something else since the analysis; it cannot be ticked.</summary>
    public bool IsMissing { get; }

    /// <summary>Its removal was confirmed before and the file could not be moved.</summary>
    public bool IsPending { get; set; }

    /// <summary>Ticked: this one stays.</summary>
    [ObservableProperty]
    private bool _isChecked;

    /// <summary>Will move to _待刪除 on confirmation.</summary>
    [ObservableProperty]
    private bool _isRemoving;
}

/// <summary>One burst, a row of the list. The suggested shot comes first.</summary>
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

    /// <summary>Something was picked here: confirming settles this burst. Otherwise it is left alone.</summary>
    public bool IsDecided => Items.Any(i => i.IsChecked) || Items is [{ IsPending: true }];

    /// <summary>What ticking the suggested shot would remove; none once the user has picked, or with no suggestion.</summary>
    public IEnumerable<ReviewItem> Extras =>
        !IsDecided && Items.Any(i => i.IsSuggested && !i.IsMissing) ? Items.Where(i => !i.IsSuggested && !i.IsMissing) : [];

    public void Update()
    {
        var decided = IsDecided;
        foreach (var item in Items)
            item.IsRemoving = decided && !item.IsChecked && !item.IsMissing;
    }

    public void Relabel() => OnPropertyChanged(nameof(Header));
}

/// <summary>
/// The review of the bursts, all of them in one list. The user ticks what to keep; in a burst with a tick the others
/// are to be removed, a burst without one is left alone. Ticks are saved at once, so closing the app loses nothing.
/// Confirming moves the unticked to _待刪除 and settles those bursts.
/// </summary>
public sealed partial class ReviewViewModel : ObservableObject
{
    private readonly ISettingsService _settings;
    private readonly PhotoAnalysisService _analysis;
    private readonly PhotoRemovalService _removal;
    private readonly IPhotoRepository _repository;
    private readonly ILogger? _logger;
    private (string Key, object[] Args)? _result;

    public ReviewViewModel(ISettingsService settings, PhotoAnalysisService analysis, PhotoRemovalService removal, IPhotoRepository repository,
        ILogger<ReviewViewModel>? logger = null)
    {
        _logger = logger;
        _settings = settings;
        _analysis = analysis;
        _removal = removal;
        _repository = repository;
        Translator.Instance.LanguageChanged += (_, _) =>
        {
            foreach (var group in Groups)
                group.Relabel();
            RaiseTexts();
        };
    }

    public ObservableCollection<ReviewGroup> Groups { get; } = [];

    /// <summary>File names listed in the confirmation.</summary>
    public ObservableCollection<string> MarkedNames { get; } = [];

    [ObservableProperty]
    private bool _isConfirming;

    /// <summary>Set by the page while it archives, undoes or imports: files are moving, so nothing is marked or removed.</summary>
    [ObservableProperty]
    [NotifyCanExecuteChangedFor(nameof(ToggleKeepCommand), nameof(ClearSelectionCommand), nameof(KeepSuggestedCommand),
        nameof(KeepGroupCommand), nameof(AskConfirmCommand), nameof(ConfirmCommand), nameof(UndoRemovalCommand))]
    private bool _isBlocked;

    /// <summary>Files or many marks are being written; the page waits for it.</summary>
    [ObservableProperty]
    [NotifyCanExecuteChangedFor(nameof(ToggleKeepCommand), nameof(ClearSelectionCommand), nameof(KeepSuggestedCommand),
        nameof(KeepGroupCommand), nameof(AskConfirmCommand), nameof(ConfirmCommand), nameof(UndoRemovalCommand))]
    private bool _isWorking;

    private bool Free => !IsBlocked && !IsWorking;
    private bool CanConfirm => Groups.Any(g => g.IsDecided) && Free;
    private bool CanClear => HasSelection && Free;
    private bool CanKeepSuggested => ExtraCount > 0 && Free;

    private IEnumerable<ReviewItem> AllItems => Groups.SelectMany(g => g.Items);

    public bool HasGroups => Groups.Count > 0;
    public int KeptCount => AllItems.Count(i => i.IsChecked);
    public int RemoveCount => AllItems.Count(i => i.IsRemoving);
    public int ExtraCount => Groups.Sum(g => g.Extras.Count());
    public bool HasSelection => Groups.Any(g => g.IsDecided);
    public bool HasExtras => ExtraCount > 0;
    public string SelectedText => Translator.Instance.Get("Photo.Review.Selected", KeptCount, RemoveCount);
    public string ExtrasText => Translator.Instance.Get("Photo.Review.KeepSuggested", ExtraCount);
    public string ResultText => _result is { } r ? Translator.Instance.Get(r.Key, r.Args) : "";

    public async Task LoadAsync()
    {
        var found = await _analysis.GroupsAsync(_settings.Current.Photos);
        var photos = (await _repository.PhotosAsync()).ToDictionary(p => p.Path, StringComparer.OrdinalIgnoreCase);
        IsConfirming = false;
        Groups.Clear();
        foreach (var group in found)
        {
            var items = group.Paths.OrderByDescending(p => p == group.Suggested)   // stable: the rest stay in time order
                .Select(p => new ReviewItem(p, p == group.Suggested, group.Blurry.Contains(p),
                    photos.TryGetValue(p, out var photo) ? photo.Mark : PhotoMark.Keep))
                .ToList();
            Groups.Add(new ReviewGroup(items, photos.TryGetValue(group.Paths[0], out var first) ? first.CapturedLocal : null));
        }

        RaiseTexts();
    }

    private void RaiseTexts()
    {
        foreach (var group in Groups)
            group.Update();
        OnPropertyChanged(nameof(HasGroups));
        OnPropertyChanged(nameof(KeptCount));
        OnPropertyChanged(nameof(RemoveCount));
        OnPropertyChanged(nameof(ExtraCount));
        OnPropertyChanged(nameof(HasSelection));
        OnPropertyChanged(nameof(HasExtras));
        OnPropertyChanged(nameof(SelectedText));
        OnPropertyChanged(nameof(ExtrasText));
        OnPropertyChanged(nameof(ResultText));
        ClearSelectionCommand.NotifyCanExecuteChanged();
        KeepSuggestedCommand.NotifyCanExecuteChanged();
        AskConfirmCommand.NotifyCanExecuteChanged();
        ConfirmCommand.NotifyCanExecuteChanged();
    }

    // The screen first, then one write for all of them.
    private async Task TickAsync(IEnumerable<ReviewItem> items, bool keep)
    {
        var changed = items.Where(i => !i.IsMissing).ToList();
        foreach (var item in changed)
            item.IsChecked = keep;

        RaiseTexts();
        var paths = changed.Select(i => i.Path).ToList();
        await Task.Run(() => _repository.SetMarksAsync(paths, keep ? PhotoMark.Chosen : PhotoMark.Keep));
    }

    [RelayCommand(CanExecute = nameof(Free))]
    private Task ToggleKeep(ReviewItem item) => TickAsync([item], !item.IsChecked);

    [RelayCommand(CanExecute = nameof(CanClear))]
    private Task ClearSelection() => WorkAsync(async () =>
    {
        foreach (var item in AllItems)
            item.IsPending = false;
        await TickAsync(AllItems, false);
    });

    /// <summary>Ticks the suggested shot of every burst not picked yet, then shows the same confirmation as usual.</summary>
    [RelayCommand(CanExecute = nameof(CanKeepSuggested))]
    private Task KeepSuggested() => WorkAsync(async () =>
    {
        await TickAsync(Groups.Where(g => g.Extras.Any()).SelectMany(g => g.Items.Where(i => i.IsSuggested)).ToList(), true);
        await ListMarkedAsync();
    });

    /// <summary>Keeps every shot of one burst and takes it off the list. No file moves.</summary>
    [RelayCommand(CanExecute = nameof(Free))]
    private Task KeepGroup(ReviewGroup group) => WorkAsync(async () =>
    {
        foreach (var item in group.Items)
            item.IsPending = false;
        await TickAsync(group.Items, false);
        var paths = group.Items.Select(i => i.Path).ToList();
        var settings = _settings.Current.Photos;
        var summary = await Task.Run(() => _removal.ConfirmAsync(paths, [], settings));
        _result = summary.ErrorKey is { } error ? (error, []) : null;
        if (summary.ErrorKey is null)
            Groups.Remove(group);
        RaiseTexts();
    });

    [RelayCommand(CanExecute = nameof(CanConfirm))]
    private Task AskConfirm() => WorkAsync(ListMarkedAsync);

    // Every file that will move, so a RAW or sidecar never goes unannounced.
    private async Task ListMarkedAsync()
    {
        var settings = _settings.Current.Photos;
        var doomed = AllItems.Where(i => i.IsRemoving).Select(i => i.Path).ToList();
        var names = await Task.Run(() => doomed
            .SelectMany(path => PhotoRemovalService.UnitOf(path, settings)?.Files.Select(f => f.Path) ?? [path])
            .Select(file => Path.GetRelativePath(settings.OutputFolder is "" ? Path.GetDirectoryName(file)! : settings.OutputFolder, file))
            .ToList());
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
        var items = Groups.Where(g => g.IsDecided).SelectMany(g => g.Items).ToList();
        var paths = items.Select(i => i.Path).ToList();
        var delete = items.Where(i => i.IsRemoving).Select(i => i.Path).ToList();
        var settings = _settings.Current.Photos;
        IsConfirming = false;
        // Remembered first, so a file that cannot be moved is offered again.
        await Task.Run(() => _repository.SetMarksAsync(delete, PhotoMark.Delete));
        var summary = await Task.Run(() => _removal.ConfirmAsync(paths, delete, settings));
        if (summary.ErrorKey is { } error)
        {
            _result = (error, []);
            RaiseTexts();
            return;
        }

        _result = summary.Failed.Count > 0
            ? ("Photo.Review.RemovedWithFailures", [summary.Removed, string.Join(", ", summary.Failed.Select(Path.GetFileName))])
            : summary.Missing.Count > 0
                ? ("Photo.Review.RemovedWithMissing", [summary.Removed, summary.Missing.Count])
                : ("Photo.Review.Removed", [summary.Removed]);
        await LoadAsync();
    });

    [RelayCommand(CanExecute = nameof(Free))]
    private Task UndoRemoval() => WorkAsync(async () =>
    {
        var outcomes = await Task.Run(() => _removal.UndoLastAsync());
        _result = outcomes.Count == 0 ? ("Photo.Review.NothingToUndo", [])
            : outcomes.All(o => o.Success) ? ("Photo.Review.Restored", [outcomes.Count])
            : ("Photo.Review.RestoreFailed", [outcomes.Count(o => !o.Success)]);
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
            _result = ("Photo.Status.Failed", [ex.Message]);
            RaiseTexts();
        }
        finally
        {
            IsWorking = false;
        }
    }
}
