using System.IO;
using System.Collections.ObjectModel;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Microsoft.Extensions.Logging;
using CatToolBox.App.Localization;
using CatToolBox.Core.Abstractions;
using CatToolBox.Core.Photos;

namespace CatToolBox.App.ViewModels.Photos;

/// <summary>A file the last run left behind, and why.</summary>
public sealed class PhotoIssue(string key, string path) : ObservableObject
{
    public string Path { get; } = path;
    public string Label => Translator.Instance.Get(key);
    public void Relabel() => OnPropertyChanged(nameof(Label));
}

/// <summary>
/// The photo organizer page: what waits in staging, the run (archive by date, then analyse) with progress and cancel,
/// the undo of the last run, and the burst review.
/// </summary>
public sealed partial class PhotosViewModel : ObservableObject
{
    public const int OrganizeTab = 0;
    public const int ReviewTab = 1;

    private readonly ISettingsService _settings;
    private readonly IStagingScanner _scanner;
    private readonly PhotoArchiveService _archive;
    private readonly PhotoAnalysisService _analysis;
    private readonly IMediaArchiver _archiver;
    private readonly IPhotoRepository _repository;
    private readonly ILogger? _logger;
    private CancellationTokenSource? _cancel;
    private Guid? _lastBatch;
    private (string Key, object[] Args)? _status;

    public PhotosViewModel(ISettingsService settings, IStagingScanner scanner, PhotoArchiveService archive, PhotoAnalysisService analysis,
        IMediaArchiver archiver, IPhotoRepository repository, ReviewViewModel review, ILogger<PhotosViewModel>? logger = null)
    {
        _settings = settings;
        _scanner = scanner;
        _archive = archive;
        _analysis = analysis;
        _archiver = archiver;
        _repository = repository;
        _logger = logger;
        Review = review;
        review.PropertyChanged += (_, e) =>
        {
            if (e.PropertyName != nameof(ReviewViewModel.IsWorking))
                return;
            StartCommand.NotifyCanExecuteChanged();
            UndoCommand.NotifyCanExecuteChanged();
            ImportCommand.NotifyCanExecuteChanged();
        };
        Translator.Instance.LanguageChanged += (_, _) =>
        {
            OnPropertyChanged(nameof(StatusText));
            foreach (var issue in Issues)
                issue.Relabel();
        };
    }

    public ReviewViewModel Review { get; }
    public ObservableCollection<string> Pending { get; } = [];
    public ObservableCollection<PhotoIssue> Issues { get; } = [];

    [ObservableProperty] private int _selectedTab = OrganizeTab;
    [ObservableProperty] private int _progressValue;
    [ObservableProperty] private int _progressMax = 1;

    [ObservableProperty]
    [NotifyCanExecuteChangedFor(nameof(StartCommand), nameof(CancelCommand), nameof(UndoCommand), nameof(ImportCommand))]
    private bool _isBusy;

    public string StatusText => _status is { } s ? Translator.Instance.Get(s.Key, s.Args) : "";

    private void Status(string key, params object[] args)
    {
        _status = (key, args);
        OnPropertyChanged(nameof(StatusText));
    }

    private bool Idle => !IsBusy && !Review.IsWorking;
    private bool CanUndo => Idle && _lastBatch is not null;

    /// <summary>At start-up: finish what was interrupted, then show the current state.</summary>
    public async Task InitializeAsync()
    {
        await GuardAsync(async () =>
        {
            var waiting = await Task.Run(() => _archiver.ResumeAsync());
            await ReloadAsync();
            if (waiting > 0)
                Status("Photo.Status.ResumePending", waiting);
        });
    }

    /// <summary>The page was opened: files may have arrived in staging, settings may have changed.</summary>
    public async Task RefreshAsync()
    {
        if (!IsBusy)
            await GuardAsync(ReloadAsync);
    }

    private async Task ReloadAsync()
    {
        var settings = _settings.Current.Photos;
        Pending.Clear();
        if (Directory.Exists(settings.StagingFolder))
        {
            var scan = await Task.Run(() => _scanner.ScanAsync(settings.StagingFolder));
            foreach (var path in scan.Ready.Concat(scan.Busy).Order(StringComparer.OrdinalIgnoreCase))
                Pending.Add(Path.GetRelativePath(settings.StagingFolder, path));
        }

        _lastBatch = await _repository.LastBatchAsync(BatchKind.Archive);
        UndoCommand.NotifyCanExecuteChanged();
        await Review.LoadAsync();
    }

    // One action at a time; an unexpected failure is shown and logged, never fatal.
    private async Task GuardAsync(Func<Task> action)
    {
        IsBusy = true;
        Review.IsBlocked = true;
        try
        {
            await action();
        }
        catch (OperationCanceledException)
        {
            Status("Photo.Status.Cancelled");
        }
        catch (Exception ex)
        {
            _logger?.LogError(ex, "Photo organizer action failed");
            Status("Photo.Status.Failed", ex.Message);
        }
        finally
        {
            IsBusy = false;
            Review.IsBlocked = false;
        }
    }

    [RelayCommand(CanExecute = nameof(Idle))]
    private Task Start() => GuardAsync(async () =>
    {
        var settings = _settings.Current.Photos;
        using var cancel = _cancel = new CancellationTokenSource();
        Issues.Clear();
        ProgressValue = 0;
        var progress = new Progress<PhotoProgress>(p => (ProgressMax, ProgressValue) = (Math.Max(1, p.Total), p.Done));

        Status("Photo.Status.Archiving");
        var summary = await Task.Run(() => _archive.RunAsync(settings, progress, cancel.Token));
        if (summary.ErrorKey is { } error)
        {
            Status(error);
            return;
        }

        Add("Photo.Issue.Duplicate", summary.Duplicates);
        Add("Photo.Issue.Unrecognized", summary.Unrecognized);
        Add("Photo.Issue.Busy", summary.Busy);
        Add("Photo.Issue.Failed", summary.Failed);

        var cancelled = summary.Cancelled;
        if (!cancelled)
        {
            Status("Photo.Status.Analyzing");
            var analysed = await Task.Run(async () =>
            {
                var leftovers = await _analysis.LeftoversAsync(settings, cancel.Token);
                var units = summary.Units.Concat(leftovers)
                    .DistinctBy(u => u.Unit.Files[0].Path, StringComparer.OrdinalIgnoreCase).ToList();
                return await _analysis.AnalyzeAsync(units, progress, cancel.Token);
            });
            Add("Photo.Issue.Unanalyzable", analysed.Unanalyzable);
            cancelled = analysed.Cancelled;
        }

        await ReloadAsync();
        if (cancelled)
            Status("Photo.Status.Cancelled");
        else
            Status("Photo.Status.Done", summary.Moved);
    });

    private void Add(string key, IReadOnlyList<string> paths)
    {
        foreach (var path in paths)
            Issues.Add(new PhotoIssue(key, path));
    }

    [RelayCommand(CanExecute = nameof(IsBusy))]
    private void Cancel() => _cancel?.Cancel();

    [RelayCommand(CanExecute = nameof(CanUndo))]
    private Task Undo() => GuardAsync(async () =>
    {
        var batch = _lastBatch!.Value;
        var outcomes = await Task.Run(() => _archiver.UndoBatchAsync(batch));
        await ReloadAsync();
        var failed = outcomes.Count(o => !o.Success);
        if (failed == 0)
            Status("Photo.Status.Undone", outcomes.Count);
        else
            Status("Photo.Status.UndoFailed", failed);
    });

    [RelayCommand(CanExecute = nameof(Idle))]
    private Task Import(string[] paths) => GuardAsync(async () =>
    {
        var settings = _settings.Current.Photos;
        if (!Directory.Exists(settings.StagingFolder))
        {
            Status(PhotoFolders.NotSetKey);
            return;
        }

        Status("Photo.Status.Importing");
        await Task.Run(() => _scanner.ImportAsync(paths, settings));
        await ReloadAsync();
        Status("Photo.Status.Imported", Pending.Count);
    });
}
