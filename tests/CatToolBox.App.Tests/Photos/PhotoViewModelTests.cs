using System.IO;
using Microsoft.Extensions.DependencyInjection;
using CatToolBox.App.Localization;
using CatToolBox.App.Services;
using CatToolBox.App.ViewModels.Photos;
using CatToolBox.Core.Abstractions;
using CatToolBox.Core.Photos;
using CatToolBox.Infrastructure;
using CatToolBox.Infrastructure.Photos;
using CatToolBox.TestSupport;

namespace CatToolBox.App.Tests.Photos;

/// <summary>The real services over a throw-away root, wired like the app.</summary>
public sealed class PhotoHarness : IDisposable
{
    private readonly TempRoot _root = new();
    private readonly ServiceProvider _services;

    public PhotoHarness()
    {
        var s = new ServiceCollection();
        s.AddLogging();
        s.AddCatToolBox(_root.Paths);
        _services = s.BuildServiceProvider();
        _services.GetRequiredService<PhotoDatabaseInitializer>().InitializeAsync().GetAwaiter().GetResult();
        Staging = Directory.CreateDirectory(Path.Combine(_root.Paths.Root, "staging")).FullName;
        Output = Directory.CreateDirectory(Path.Combine(_root.Paths.Root, "out")).FullName;
    }

    public string Staging { get; }
    public string Output { get; }
    public ISettingsService Settings => _services.GetRequiredService<ISettingsService>();
    public IPhotoRepository Repository => _services.GetRequiredService<IPhotoRepository>();

    public T Get<T>() where T : notnull => _services.GetRequiredService<T>();

    public void UseFolders() =>
        Settings.Update(Settings.Current with { Photos = Settings.Current.Photos with { StagingFolder = Staging, OutputFolder = Output } });

    public ReviewViewModel Review() => new(Settings, Get<PhotoAnalysisService>(), Get<PhotoRemovalService>(), Repository);

    public PhotosViewModel Page() => new(Settings, Get<IStagingScanner>(), Get<PhotoArchiveService>(), Get<PhotoAnalysisService>(),
        Get<IMediaArchiver>(), Repository, Review());

    /// <summary>A JPG taken at 10:00:&lt;second&gt; on 2026-12-25, waiting in staging.</summary>
    public string Shot(string name, int second)
    {
        var path = Path.Combine(Staging, name);
        File.WriteAllBytes(path, MediaFiles.ExifJpeg($"2026:12:25 10:00:{second:00}"));
        return path;
    }

    public string Archived(string name) => Path.Combine(Output, "261225", "照片", name);

    public void Dispose()
    {
        _services.Dispose();
        Microsoft.Data.Sqlite.SqliteConnection.ClearAllPools();
        _root.Dispose();
    }
}

[Collection("Translator")]
public sealed class PhotoViewModelTests : IDisposable
{
    private readonly PhotoHarness _h = new();

    public PhotoViewModelTests()
    {
        Translator.Instance.UseLoader(language => Repo.ReadDictionary($"Strings.{language}.xaml"));
        Translator.Instance.SetLanguage(AppLanguages.TraditionalChinese);
    }

    public void Dispose()
    {
        Translator.Instance.UseLoader(null);
        _h.Dispose();
    }

    [Fact]
    public async Task Without_folders_start_only_says_so()
    {
        var page = _h.Page();

        await page.StartCommand.ExecuteAsync(null);

        Assert.Equal(Translator.Instance.Get(PhotoFolders.NotSetKey), page.StatusText);
        Assert.False(page.IsBusy);
    }

    [Fact]
    public async Task Start_archives_fills_the_review_and_can_be_undone()
    {
        _h.UseFolders();
        _h.Shot("a.jpg", 0);
        _h.Shot("b.jpg", 1);
        var page = _h.Page();
        await page.RefreshAsync();
        Assert.Equal(2, page.Pending.Count);

        await page.StartCommand.ExecuteAsync(null);

        Assert.True(File.Exists(_h.Archived("a.jpg")));
        Assert.Empty(page.Pending);
        Assert.Equal(2, page.Review.Items.Count);
        Assert.True(page.UndoCommand.CanExecute(null));

        await page.UndoCommand.ExecuteAsync(null);

        Assert.Equal(2, page.Pending.Count);
        Assert.Empty(page.Review.Items);
        Assert.False(page.UndoCommand.CanExecute(null));
    }

    [Fact]
    public async Task Photos_archived_but_not_analysed_are_picked_up_by_the_next_run()
    {
        _h.UseFolders();
        _h.Shot("a.jpg", 0);
        _h.Shot("b.jpg", 1);
        await _h.Get<PhotoArchiveService>().RunAsync(_h.Settings.Current.Photos);   // as if the app stopped before the analysis
        var page = _h.Page();

        await page.StartCommand.ExecuteAsync(null);

        Assert.Equal(2, page.Review.Items.Count);
    }

    private async Task<ReviewViewModel> TwoBursts()
    {
        _h.UseFolders();
        foreach (var (name, second) in new[] { ("a.jpg", 0), ("b.jpg", 1), ("c.jpg", 30), ("d.jpg", 31) })
            _h.Shot(name, second);
        var page = _h.Page();
        await page.StartCommand.ExecuteAsync(null);
        return page.Review;
    }

    [Fact]
    public async Task Everything_is_kept_until_marked_and_marks_are_saved()
    {
        var review = await TwoBursts();
        Assert.Equal(0, review.MarkedCount);
        Assert.All(review.Items, i => Assert.False(i.IsDelete));

        await review.ToggleMarkCommand.ExecuteAsync(review.Items[1]);
        var reloaded = _h.Review();
        await reloaded.LoadAsync();

        Assert.Equal(1, reloaded.MarkedCount);
        Assert.True(reloaded.Items[1].IsDelete);
    }

    [Fact]
    public async Task Keep_suggested_only_marks_the_others_and_keep_all_takes_it_back()
    {
        var review = await TwoBursts();
        // the test files hold no picture, so give the first group a sharpest shot
        var path = review.Items[1].Path;
        var record = (await _h.Repository.PhotosAsync()).Single(p => p.Path == path);
        await _h.Repository.UpsertPhotoAsync(record with { Sharpness = 50, Unanalyzable = false });
        await review.LoadAsync();

        await review.KeepSuggestedOnlyCommand.ExecuteAsync(null);
        Assert.Equal([true, false], review.Items.Select(i => i.IsDelete));

        await review.KeepAllCommand.ExecuteAsync(null);
        Assert.Equal(0, review.MarkedCount);
    }

    [Fact]
    public async Task Confirming_moves_the_marked_and_leaves_unseen_bursts_for_later()
    {
        var review = await TwoBursts();
        await review.ToggleMarkCommand.ExecuteAsync(review.Items[0]);

        review.AskConfirmCommand.Execute(null);
        Assert.Equal([Path.Combine("261225", "照片", "a.jpg")], review.MarkedNames);
        Assert.True(File.Exists(_h.Archived("a.jpg")));   // nothing moves before the confirmation

        await review.ConfirmCommand.ExecuteAsync(null);

        Assert.False(File.Exists(_h.Archived("a.jpg")));
        Assert.Equal(["c.jpg", "d.jpg"], review.Items.Select(i => i.Name));

        await review.UndoRemovalCommand.ExecuteAsync(null);
        Assert.True(File.Exists(_h.Archived("a.jpg")));
        Assert.Equal(1, review.MarkedCount);
    }

    [Fact]
    public async Task The_confirmation_lists_every_file_that_will_move()
    {
        var review = await TwoBursts();
        File.WriteAllText(_h.Archived("a.cr2"), "raw");
        await review.ToggleMarkCommand.ExecuteAsync(review.Items[0]);

        review.AskConfirmCommand.Execute(null);

        Assert.Equal(["a.cr2", "a.jpg"], review.MarkedNames.Select(Path.GetFileName).Order());
    }

    [Fact]
    public async Task Nothing_can_be_removed_while_the_page_is_moving_files()
    {
        var review = await TwoBursts();

        review.IsBlocked = true;

        Assert.False(review.ConfirmCommand.CanExecute(null));
        Assert.False(review.AskConfirmCommand.CanExecute(null));
        Assert.False(review.UndoRemovalCommand.CanExecute(null));
    }

    [Fact]
    public async Task A_missing_file_is_shown_as_missing_and_not_counted()
    {
        var review = await TwoBursts();
        await review.ToggleMarkCommand.ExecuteAsync(review.Items[0]);
        File.Delete(_h.Archived("a.jpg"));

        await review.LoadAsync();

        Assert.True(review.Items[0].IsMissing);
        Assert.Equal(0, review.MarkedCount);
    }

    [Fact]
    public async Task Switching_language_relabels_without_reloading()
    {
        var review = await TwoBursts();
        review.NextCommand.Execute(null);
        var items = review.Items.ToList();
        var chinese = review.GroupText;

        Translator.Instance.SetLanguage(AppLanguages.English);

        Assert.NotEqual(chinese, review.GroupText);
        Assert.Equal(items, review.Items);
    }

    [Fact]
    public void Photo_settings_are_saved_as_they_change()
    {
        var settings = new PhotoSettingsViewModel(_h.Settings, new FixedPicker(_h.Staging));
        settings.Load();

        settings.BrowseStagingCommand.Execute(null);
        settings.BurstSeconds = 5;

        Assert.Equal((_h.Staging, 5), (_h.Settings.Current.Photos.StagingFolder, _h.Settings.Current.Photos.BurstSeconds));
        Assert.Equal("", settings.Error);

        settings.OutputFolder = _h.Staging;
        Assert.Equal(Translator.Instance.Get(PhotoFolders.NestedKey), settings.Error);
    }

    private sealed class FixedPicker(string folder) : IFolderPicker
    {
        public string? Pick(string current) => folder;
    }
}
