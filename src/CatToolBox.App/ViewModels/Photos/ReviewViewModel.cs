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
    public ReviewItem(string path, bool suggested, bool blurry, bool delete)
    {
        Path = path;
        IsMissing = !File.Exists(path);
        IsSuggested = suggested;
        IsBlurry = blurry;
        _isDelete = delete;
    }

    public string Path { get; }
    public string Name => System.IO.Path.GetFileName(Path);
    public bool IsSuggested { get; }
    public bool IsBlurry { get; }

    /// <summary>Moved away by something else since the analysis; it cannot be marked.</summary>
    public bool IsMissing { get; }

    [ObservableProperty]
    private bool _isDelete;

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

    /// <summary>Everything but the suggested shot; none when there is no suggestion to keep.</summary>
    public IEnumerable<ReviewItem> Extras =>
        Items.Any(i => i.IsSuggested && !i.IsMissing) ? Items.Where(i => !i.IsSuggested && !i.IsMissing) : [];

    public void Relabel() => OnPropertyChanged(nameof(Header));
}

/// <summary>
/// The review of the bursts, all of them in one list. Everything is kept until selected; a selection is saved at once,
/// so closing the app loses nothing. Confirming moves the selected units to _待刪除 and settles the bursts they are in;
/// the others stay until selected or kept as a whole.
/// </summary>
public sealed partial class ReviewViewModel : ObservableObject
{
    private readonly ISettingsService _settings;
    private readonly PhotoAnalysisService _analysis;
    private readonly PhotoRemovalService _removal;
    private readonly IPhotoRepository _repository;
    private readonly ILogger? _logger;
    private readonly HashSet<string> _marked = new(StringComparer.OrdinalIgnoreCase);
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
    [NotifyCanExecuteChangedFor(nameof(ToggleMarkCommand), nameof(ClearSelectionCommand), nameof(SelectExtrasCommand),
        nameof(KeepGroupCommand), nameof(AskConfirmCommand), nameof(ConfirmCommand), nameof(UndoRemovalCommand))]
    private bool _isBlocked;

    /// <summary>Files or many marks are being written; the page waits for it.</summary>
    [ObservableProperty]
    [NotifyCanExecuteChangedFor(nameof(ToggleMarkCommand), nameof(ClearSelectionCommand), nameof(SelectExtrasCommand),
        nameof(KeepGroupCommand), nameof(AskConfirmCommand), nameof(ConfirmCommand), nameof(UndoRemovalCommand))]
    private bool _isWorking;

    private bool Free => !IsBlocked && !IsWorking;
    private bool CanUseSelection => MarkedCount > 0 && Free;
    private bool CanSelectExtras => ExtraCount > 0 && Free;

    private IEnumerable<ReviewItem> AllItems => Groups.SelectMany(g => g.Items);

    public bool HasGroups => Groups.Count > 0;
    public int MarkedCount => _marked.Count;
    public int ExtraCount => Groups.Sum(g => g.Extras.Count());
    public bool HasSelection => MarkedCount > 0;
    public bool HasExtras => ExtraCount > 0;
    public string SelectedText => Translator.Instance.Get("Photo.Review.Selected", MarkedCount);
    public string ExtrasText => Translator.Instance.Get("Photo.Review.SelectExtras", ExtraCount);
    public string ResultText => _result is { } r ? Translator.Instance.Get(r.Key, r.Args) : "";

    public async Task LoadAsync()
    {
        var found = await _analysis.GroupsAsync(_settings.Current.Photos);
        var photos = (await _repository.PhotosAsync()).ToDictionary(p => p.Path, StringComparer.OrdinalIgnoreCase);
        _marked.Clear();
        _marked.UnionWith(found.SelectMany(g => g.Paths)
            .Where(p => photos.TryGetValue(p, out var photo) && photo.Mark == PhotoMark.Delete && File.Exists(p)));
        IsConfirming = false;
        Groups.Clear();
        foreach (var group in found)
        {
            var items = group.Paths.OrderByDescending(p => p == group.Suggested)   // stable: the rest stay in time order
                .Select(p => new ReviewItem(p, p == group.Suggested, group.Blurry.Contains(p), _marked.Contains(p)))
                .ToList();
            Groups.Add(new ReviewGroup(items, photos.TryGetValue(group.Paths[0], out var first) ? first.CapturedLocal : null));
        }

        RaiseTexts();
    }

    private void RaiseTexts()
    {
        OnPropertyChanged(nameof(HasGroups));
        OnPropertyChanged(nameof(MarkedCount));
        OnPropertyChanged(nameof(ExtraCount));
        OnPropertyChanged(nameof(HasSelection));
        OnPropertyChanged(nameof(HasExtras));
        OnPropertyChanged(nameof(SelectedText));
        OnPropertyChanged(nameof(ExtrasText));
        OnPropertyChanged(nameof(ResultText));
        ClearSelectionCommand.NotifyCanExecuteChanged();
        SelectExtrasCommand.NotifyCanExecuteChanged();
        AskConfirmCommand.NotifyCanExecuteChanged();
    }

    // The screen first, then one write for all of them.
    private async Task MarkAsync(IEnumerable<ReviewItem> items, bool delete)
    {
        var changed = items.Where(i => !i.IsMissing).ToList();
        foreach (var item in changed)
        {
            item.IsDelete = delete;
            if (delete)
                _marked.Add(item.Path);
            else
                _marked.Remove(item.Path);
        }

        RaiseTexts();
        var paths = changed.Select(i => i.Path).ToList();
        await Task.Run(() => _repository.SetMarksAsync(paths, delete ? PhotoMark.Delete : PhotoMark.Keep));
    }

    [RelayCommand(CanExecute = nameof(Free))]
    private Task ToggleMark(ReviewItem item) => MarkAsync([item], !item.IsDelete);

    [RelayCommand(CanExecute = nameof(CanUseSelection))]
    private Task ClearSelection() => WorkAsync(() => MarkAsync(AllItems.Where(i => i.IsDelete), false));

    /// <summary>Selects everything but the suggested shots, then shows the same confirmation as usual.</summary>
    [RelayCommand(CanExecute = nameof(CanSelectExtras))]
    private Task SelectExtras() => WorkAsync(async () =>
    {
        await MarkAsync(Groups.SelectMany(g => g.Extras), true);
        await ListMarkedAsync();
    });

    /// <summary>Keeps every shot of one burst and takes it off the list. No file moves.</summary>
    [RelayCommand(CanExecute = nameof(Free))]
    private Task KeepGroup(ReviewGroup group) => WorkAsync(async () =>
    {
        await MarkAsync(group.Items, false);
        var paths = group.Items.Select(i => i.Path).ToList();
        var settings = _settings.Current.Photos;
        var summary = await Task.Run(() => _removal.ConfirmAsync(paths, [], settings));
        _result = summary.ErrorKey is { } error ? (error, []) : null;
        if (summary.ErrorKey is null)
            Groups.Remove(group);
        RaiseTexts();
    });

    [RelayCommand(CanExecute = nameof(CanUseSelection))]
    private Task AskConfirm() => WorkAsync(ListMarkedAsync);

    // Every file that will move, so a RAW or sidecar never goes unannounced.
    private async Task ListMarkedAsync()
    {
        var settings = _settings.Current.Photos;
        var marked = AllItems.Where(i => i.IsDelete).Select(i => i.Path).ToList();
        var names = await Task.Run(() => marked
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

    [RelayCommand(CanExecute = nameof(CanUseSelection))]
    private Task Confirm() => WorkAsync(async () =>
    {
        var paths = Groups.Where(g => g.Items.Any(i => i.IsDelete)).SelectMany(g => g.Items).Select(i => i.Path).ToList();
        var delete = paths.Where(_marked.Contains).ToList();
        var settings = _settings.Current.Photos;
        IsConfirming = false;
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
