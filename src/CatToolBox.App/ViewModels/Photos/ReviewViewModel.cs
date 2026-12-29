using System.IO;
using System.Collections.ObjectModel;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Microsoft.Extensions.Logging;
using CatToolBox.App.Localization;
using CatToolBox.Core.Abstractions;
using CatToolBox.Core.Photos;

namespace CatToolBox.App.ViewModels.Photos;

/// <summary>One picture of the burst on screen.</summary>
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
    [NotifyPropertyChangedFor(nameof(MarkText))]
    private bool _isDelete;

    public string MarkText => Translator.Instance.Get(IsMissing ? "Photo.Review.Missing" : IsDelete ? "Photo.Review.Delete" : "Photo.Review.Keep");

    public void Relabel() => OnPropertyChanged(nameof(MarkText));
}

/// <summary>
/// The review of the bursts, one at a time. Everything is kept until marked; a mark is saved at once, so closing the app
/// loses nothing. Confirming moves the marked units to _待刪除 and settles the bursts that were looked at (or hold a
/// mark); bursts never looked at stay for later.
/// </summary>
public sealed partial class ReviewViewModel : ObservableObject
{
    private readonly ISettingsService _settings;
    private readonly PhotoAnalysisService _analysis;
    private readonly PhotoRemovalService _removal;
    private readonly IPhotoRepository _repository;
    private readonly ILogger? _logger;
    private readonly HashSet<string> _seen = new(StringComparer.OrdinalIgnoreCase);
    private readonly HashSet<string> _marked = new(StringComparer.OrdinalIgnoreCase);
    private IReadOnlyList<PhotoGroup> _groups = [];
    private int _index;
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
            foreach (var item in Items)
                item.Relabel();
            RaiseTexts();
        };
    }

    public ObservableCollection<ReviewItem> Items { get; } = [];

    /// <summary>File names listed in the confirmation.</summary>
    public ObservableCollection<string> MarkedNames { get; } = [];

    [ObservableProperty]
    private bool _isConfirming;

    /// <summary>Set by the page while it archives, undoes or imports: files are moving, so nothing is removed.</summary>
    [ObservableProperty]
    [NotifyCanExecuteChangedFor(nameof(AskConfirmCommand), nameof(ConfirmCommand), nameof(UndoRemovalCommand))]
    private bool _isBlocked;

    /// <summary>A removal or its undo is running; the page waits for it.</summary>
    [ObservableProperty]
    [NotifyCanExecuteChangedFor(nameof(AskConfirmCommand), nameof(ConfirmCommand), nameof(UndoRemovalCommand))]
    private bool _isWorking;

    private bool Free => !IsBlocked && !IsWorking;
    private bool CanAsk => HasGroups && Free;

    public bool HasGroups => _groups.Count > 0;
    public int MarkedCount => _marked.Count;
    public string GroupText => HasGroups ? Translator.Instance.Get("Photo.Review.Group", _index + 1, _groups.Count, Items.Count) : "";
    public string MarkedText => Translator.Instance.Get("Photo.Review.Marked", MarkedCount);
    public string ConfirmText => Translator.Instance.Get(MarkedCount == 0 ? "Photo.Review.ConfirmNone" : "Photo.Review.ConfirmTitle");
    public string ResultText => _result is { } r ? Translator.Instance.Get(r.Key, r.Args) : "";

    public async Task LoadAsync()
    {
        var keep = Items.FirstOrDefault()?.Path;
        _groups = await _analysis.GroupsAsync(_settings.Current.Photos);
        var photos = (await _repository.PhotosAsync()).ToDictionary(p => p.Path, StringComparer.OrdinalIgnoreCase);
        _marked.Clear();
        _marked.UnionWith(_groups.SelectMany(g => g.Paths)
            .Where(p => photos.TryGetValue(p, out var photo) && photo.Mark == PhotoMark.Delete && File.Exists(p)));
        var at = keep is null ? -1 : Enumerable.Range(0, _groups.Count).FirstOrDefault(i => _groups[i].Paths.Contains(keep), -1);
        _index = at >= 0 ? at : Math.Clamp(_index, 0, Math.Max(0, _groups.Count - 1));
        IsConfirming = false;
        Show();
    }

    private void Show()
    {
        Items.Clear();
        if (HasGroups)
        {
            var group = _groups[_index];
            foreach (var path in group.Paths)
            {
                _seen.Add(path);
                Items.Add(new ReviewItem(path, path == group.Suggested, group.Blurry.Contains(path), _marked.Contains(path)));
            }
        }

        RaiseTexts();
        PreviousCommand.NotifyCanExecuteChanged();
        NextCommand.NotifyCanExecuteChanged();
        KeepSuggestedOnlyCommand.NotifyCanExecuteChanged();
    }

    private void RaiseTexts()
    {
        OnPropertyChanged(nameof(HasGroups));
        OnPropertyChanged(nameof(MarkedCount));
        OnPropertyChanged(nameof(GroupText));
        OnPropertyChanged(nameof(MarkedText));
        OnPropertyChanged(nameof(ResultText));
        OnPropertyChanged(nameof(ConfirmText));
        AskConfirmCommand.NotifyCanExecuteChanged();
    }

    private async Task MarkAsync(ReviewItem item, bool delete)
    {
        if (item.IsMissing)
            return;
        item.IsDelete = delete;
        if (delete)
            _marked.Add(item.Path);
        else
            _marked.Remove(item.Path);
        await _repository.SetMarkAsync(item.Path, delete ? PhotoMark.Delete : PhotoMark.Keep);
        RaiseTexts();
    }

    [RelayCommand]
    private Task ToggleMark(ReviewItem item) => MarkAsync(item, !item.IsDelete);

    private bool CanKeepSuggested => Items.Any(i => i.IsSuggested && !i.IsMissing);

    [RelayCommand(CanExecute = nameof(CanKeepSuggested))]
    private async Task KeepSuggestedOnly()
    {
        foreach (var item in Items.ToList())
            await MarkAsync(item, !item.IsSuggested);
    }

    [RelayCommand]
    private async Task KeepAll()
    {
        foreach (var item in Items.ToList())
            await MarkAsync(item, false);
    }

    private bool CanGoBack => _index > 0;
    private bool CanGoOn => _index < _groups.Count - 1;

    [RelayCommand(CanExecute = nameof(CanGoBack))]
    private void Previous()
    {
        _index--;
        Show();
    }

    [RelayCommand(CanExecute = nameof(CanGoOn))]
    private void Next()
    {
        _index++;
        Show();
    }

    [RelayCommand(CanExecute = nameof(CanAsk))]
    private void AskConfirm()
    {
        // Every file that will move, so a RAW or sidecar never goes unannounced.
        var settings = _settings.Current.Photos;
        MarkedNames.Clear();
        foreach (var path in _groups.SelectMany(g => g.Paths).Where(_marked.Contains))
        {
            var files = PhotoRemovalService.UnitOf(path, settings)?.Files.Select(f => f.Path) ?? [path];
            foreach (var file in files)
                MarkedNames.Add(Path.GetRelativePath(settings.OutputFolder is "" ? Path.GetDirectoryName(file)! : settings.OutputFolder, file));
        }

        IsConfirming = true;
    }

    [RelayCommand]
    private void CancelConfirm() => IsConfirming = false;

    [RelayCommand(CanExecute = nameof(Free))]
    private Task Confirm() => WorkAsync(async () =>
    {
        var paths = _groups.Where(g => g.Paths.Any(p => _seen.Contains(p) || _marked.Contains(p))).SelectMany(g => g.Paths).ToList();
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
        _seen.Clear();
        _index = 0;
        Items.Clear();
        await LoadAsync();
    });

    [RelayCommand(CanExecute = nameof(Free))]
    private Task UndoRemoval() => WorkAsync(async () =>
    {
        var outcomes = await Task.Run(() => _removal.UndoLastAsync());
        _result = outcomes.Count == 0 ? ("Photo.Review.NothingToUndo", [])
            : outcomes.All(o => o.Success) ? ("Photo.Review.Restored", [outcomes.Count])
            : ("Photo.Review.RestoreFailed", [outcomes.Count(o => !o.Success)]);
        _seen.Clear();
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
