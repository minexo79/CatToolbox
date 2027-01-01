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
        Assert.Equal(2, Items(page.Review).Count);
        Assert.True(page.UndoCommand.CanExecute(null));

        await page.UndoCommand.ExecuteAsync(null);

        Assert.Equal(2, page.Pending.Count);
        Assert.Empty(page.Review.Groups);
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

        Assert.Equal(2, Items(page.Review).Count);
    }

    [Fact]
    public async Task Cancel_is_offered_while_archiving_and_not_afterwards()
    {
        _h.UseFolders();
        _h.Shot("a.jpg", 0);
        var page = _h.Page();
        var offered = new List<bool>();
        page.PropertyChanged += (_, e) =>
        {
            if (e.PropertyName == nameof(page.StatusText) && page.IsBusy)
                offered.Add(page.CancelCommand.CanExecute(null));
        };
        await page.StartCommand.ExecuteAsync(null);
        Assert.True(offered[0]);
        Assert.False(page.CancelCommand.CanExecute(null));

        offered.Clear();
        page.PropertyChanged += (_, e) =>
        {
            if (e.PropertyName == nameof(page.IsBusy) && page.IsBusy)
                offered.Add(page.CancelCommand.CanExecute(null));
        };
        await page.UndoCommand.ExecuteAsync(null);

        Assert.NotEmpty(offered);
        Assert.DoesNotContain(true, offered);
    }

    private static List<ReviewItem> Items(ReviewViewModel review) => review.Groups.SelectMany(g => g.Items).ToList();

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
    public async Task The_strip_lists_every_burst_shot_with_the_first_one_shown()
    {
        var review = await TwoBursts();

        Assert.Equal(Items(review), review.Strip);
        Assert.Same(review.Strip[0], review.Current);
        Assert.Equal("1 / 4", review.PositionText);
        Assert.Equal([true, false, true, false], review.Strip.Select(i => i.IsGroupStart));
        Assert.Same(review.Groups[0], review.CurrentGroup);
    }

    [Fact]
    public async Task E_keeps_the_shown_shot_and_pressing_again_lets_it_go()
    {
        var review = await TwoBursts();
        var shown = review.Current!;

        await review.ToggleCurrentCommand.ExecuteAsync(null);
        Assert.True(shown.IsChecked);
        await review.ToggleCurrentCommand.ExecuteAsync(null);

        Assert.False(shown.IsChecked);
        Assert.Same(shown, review.Current);
    }

    [Fact]
    public async Task E_on_the_next_shot_counts_while_the_last_one_is_still_being_saved()
    {
        var review = await TwoBursts();
        var first = review.Current!;

        var saving = review.ToggleCurrentCommand.ExecuteAsync(null);
        review.NextCommand.Execute(null);
        Assert.True(review.ToggleCurrentCommand.CanExecute(null));
        var second = review.ToggleCurrentCommand.ExecuteAsync(null);
        await Task.WhenAll(saving, second);

        Assert.True(first.IsChecked);
        Assert.True(review.Current!.IsChecked);
        Assert.NotSame(first, review.Current);
    }

    private sealed class FixedInfo : IPhotoInfoReader
    {
        public PhotoInfo Read(string path) => new() { Taken = "2026/12/25 10:00:00", Iso = "200", Shutter = "1/1600 s", FocalLength = "17.4 mm" };
    }

    [Fact]
    public async Task The_info_card_lists_what_the_file_says_on_one_line()
    {
        await TwoBursts();
        var review = new ReviewViewModel(_h.Settings, _h.Get<PhotoAnalysisService>(), _h.Get<PhotoRemovalService>(), _h.Repository, info: new FixedInfo());
        await review.LoadAsync();
        await review.Capturing;

        Assert.Equal("2026/12/25 10:00:00", review.TakenText);
        Assert.Equal("ISO 200 · 1/1600 s · 17.4 mm", review.ShotLine);
    }

    [Fact]
    public async Task Arrows_walk_the_strip_and_stop_at_both_ends()
    {
        var review = await TwoBursts();

        review.PreviousCommand.Execute(null);
        Assert.Same(review.Strip[0], review.Current);
        for (var i = 0; i < 6; i++)
            review.NextCommand.Execute(null);

        Assert.Same(review.Strip[3], review.Current);
        Assert.Equal("4 / 4", review.PositionText);
        Assert.Same(review.Groups[1], review.CurrentGroup);
    }

    [Fact]
    public async Task Keeping_a_whole_burst_moves_on_to_the_next_one()
    {
        var review = await TwoBursts();

        await review.KeepGroupCommand.ExecuteAsync(review.Groups[0]);

        Assert.Equal(2, review.Strip.Count);
        Assert.Same(review.Groups[0].Items[0], review.Current);
    }

    [Fact]
    public async Task The_shown_shot_stays_shown_after_a_reload()
    {
        var review = await TwoBursts();
        review.NextCommand.Execute(null);
        var path = review.Current!.Path;

        await review.LoadAsync();

        Assert.Equal(path, review.Current!.Path);
    }

    // The test files hold no picture, so the sharpness is written by hand.
    private async Task Sharpen(ReviewViewModel review, string name)
    {
        var record = (await _h.Repository.PhotosAsync()).Single(p => p.Path == _h.Archived(name));
        await _h.Repository.UpsertPhotoAsync(record with { Sharpness = 50, Unanalyzable = false });
        await review.LoadAsync();
    }

    [Fact]
    public async Task Every_burst_is_listed_and_every_unticked_shot_is_to_be_removed()
    {
        var review = await TwoBursts();

        Assert.Equal([["a.jpg", "b.jpg"], ["c.jpg", "d.jpg"]], review.Groups.Select(g => g.Items.Select(i => i.Name).ToArray()));
        Assert.All(Items(review), i => Assert.True(!i.IsChecked && i.IsRemoving));
        Assert.Equal((0, 4), (review.KeptCount, review.RemoveCount));
        Assert.True(review.AskConfirmCommand.CanExecute(null));
        Assert.All(review.Groups, g => Assert.True(g.RemovesAll));
        Assert.All(Items(review), i => Assert.False(i.IsDimmed));   // still to be judged, so shown in full
    }

    [Fact]
    public async Task The_ticked_shot_stays_and_every_other_one_is_to_be_removed()
    {
        var review = await TwoBursts();

        await review.ToggleKeepCommand.ExecuteAsync(Items(review)[1]);

        Assert.Equal([(false, true), (true, false), (false, true), (false, true)], Items(review).Select(i => (i.IsChecked, i.IsRemoving)));
        Assert.Equal((1, 3), (review.KeptCount, review.RemoveCount));
        Assert.Equal([true, false, false, false], Items(review).Select(i => i.IsDimmed));
        Assert.Equal([false, true], review.Groups.Select(g => g.RemovesAll));
        var reloaded = _h.Review();
        await reloaded.LoadAsync();
        Assert.True(Items(reloaded)[1].IsChecked);
        Assert.True(Items(reloaded)[0].IsRemoving);
    }

    [Fact]
    public async Task Confirming_without_any_tick_removes_the_whole_bursts()
    {
        var review = await TwoBursts();

        await review.AskConfirmCommand.ExecuteAsync(null);
        Assert.Equal(4, review.MarkedNames.Count);
        await review.ConfirmCommand.ExecuteAsync(null);

        Assert.All(new[] { "a.jpg", "b.jpg", "c.jpg", "d.jpg" }, n => Assert.False(File.Exists(_h.Archived(n))));
        Assert.Empty(review.Groups);
        Assert.False(review.ConfirmCommand.CanExecute(null));
    }

    [Fact]
    public async Task The_suggested_shot_comes_first()
    {
        var review = await TwoBursts();

        await Sharpen(review, "b.jpg");

        Assert.Equal(["b.jpg", "a.jpg"], review.Groups[0].Items.Select(i => i.Name));
    }

    [Fact]
    public async Task Ticking_the_suggested_shots_asks_before_moving_the_others()
    {
        var review = await TwoBursts();
        await Sharpen(review, "b.jpg");
        Assert.Equal(3, review.ExtraCount);   // a.jpg, and the whole second burst, which has no suggestion

        await review.KeepSuggestedCommand.ExecuteAsync(null);

        Assert.True(review.IsConfirming);
        Assert.True(review.Groups[0].Items[0].IsChecked);
        Assert.Equal((1, 3), (review.KeptCount, review.RemoveCount));
        Assert.Equal(["a.jpg", "c.jpg", "d.jpg"], review.MarkedNames.Select(Path.GetFileName).Order());
        Assert.True(File.Exists(_h.Archived("a.jpg")));
    }

    [Fact]
    public async Task Ticking_the_suggested_shots_does_not_overrule_a_burst_already_picked()
    {
        var review = await TwoBursts();
        await Sharpen(review, "b.jpg");
        await review.ToggleKeepCommand.ExecuteAsync(review.Groups[0].Items[1]);   // a.jpg, not the suggested one

        Assert.False(review.HasExtras);
        Assert.False(review.KeepSuggestedCommand.CanExecute(null));
    }

    [Fact]
    public async Task Clearing_the_selection_unticks_everything_and_is_saved()
    {
        var review = await TwoBursts();
        await review.ToggleKeepCommand.ExecuteAsync(Items(review)[0]);
        await review.ToggleKeepCommand.ExecuteAsync(Items(review)[2]);

        await review.ClearSelectionCommand.ExecuteAsync(null);

        Assert.Equal((0, 4), (review.KeptCount, review.RemoveCount));
        Assert.All(await _h.Repository.PhotosAsync(), p => Assert.Equal(PhotoMark.Keep, p.Mark));
    }

    [Fact]
    public async Task Confirming_moves_every_unticked_shot_and_can_be_undone()
    {
        var review = await TwoBursts();
        await review.ToggleKeepCommand.ExecuteAsync(Items(review)[1]);

        await review.AskConfirmCommand.ExecuteAsync(null);
        Assert.Equal(["a.jpg", "c.jpg", "d.jpg"], review.MarkedNames.Select(Path.GetFileName).Order());
        Assert.True(File.Exists(_h.Archived("a.jpg")));   // nothing moves before the confirmation

        await review.ConfirmCommand.ExecuteAsync(null);

        Assert.False(File.Exists(_h.Archived("a.jpg")));
        Assert.True(File.Exists(_h.Archived("b.jpg")));
        Assert.False(File.Exists(_h.Archived("c.jpg")));
        Assert.Empty(review.Groups);

        await review.UndoRemovalCommand.ExecuteAsync(null);
        Assert.True(File.Exists(_h.Archived("a.jpg")));
        Assert.Equal((1, 3), (review.KeptCount, review.RemoveCount));
    }

    [Fact]
    public async Task A_shot_that_could_not_be_moved_stays_listed_to_be_tried_again()
    {
        var review = await TwoBursts();
        await review.ToggleKeepCommand.ExecuteAsync(Items(review)[1]);
        using (new FileStream(_h.Archived("a.jpg"), FileMode.Open, FileAccess.Read, FileShare.None))
            await review.ConfirmCommand.ExecuteAsync(null);

        var left = review.Groups.First(g => g.Items.Any(i => i.Name == "a.jpg"));
        Assert.Single(left.Items);
        Assert.True(left.Items[0].IsRemoving);

        await review.ConfirmCommand.ExecuteAsync(null);
        Assert.False(File.Exists(_h.Archived("a.jpg")));
    }

    [Fact]
    public async Task Keeping_a_whole_burst_takes_it_off_the_list_without_moving_anything()
    {
        var review = await TwoBursts();
        await review.ToggleKeepCommand.ExecuteAsync(Items(review)[0]);

        await review.KeepGroupCommand.ExecuteAsync(review.Groups[0]);

        Assert.Equal(["c.jpg", "d.jpg"], Items(review).Select(i => i.Name));
        Assert.Equal((0, 2), (review.KeptCount, review.RemoveCount));
        Assert.True(File.Exists(_h.Archived("b.jpg")));
        var reloaded = _h.Review();
        await reloaded.LoadAsync();
        Assert.Single(reloaded.Groups);
    }

    [Fact]
    public async Task The_confirmation_lists_every_file_that_will_move()
    {
        var review = await TwoBursts();
        File.WriteAllText(_h.Archived("a.cr2"), "raw");
        await review.ToggleKeepCommand.ExecuteAsync(Items(review)[1]);

        await review.AskConfirmCommand.ExecuteAsync(null);

        Assert.Equal(["a.cr2", "a.jpg", "c.jpg", "d.jpg"], review.MarkedNames.Select(Path.GetFileName).Order());
    }

    [Fact]
    public async Task Nothing_can_be_ticked_or_removed_while_the_page_is_moving_files()
    {
        var review = await TwoBursts();
        await review.ToggleKeepCommand.ExecuteAsync(Items(review)[0]);

        review.IsBlocked = true;

        Assert.False(review.ConfirmCommand.CanExecute(null));
        Assert.False(review.AskConfirmCommand.CanExecute(null));
        Assert.False(review.UndoRemovalCommand.CanExecute(null));
        Assert.False(review.ToggleKeepCommand.CanExecute(Items(review)[1]));
        Assert.False(review.KeepSuggestedCommand.CanExecute(null));
        Assert.False(review.ClearSelectionCommand.CanExecute(null));
        Assert.False(review.KeepGroupCommand.CanExecute(review.Groups[0]));
    }

    [Fact]
    public async Task A_missing_file_is_shown_as_missing_and_not_counted()
    {
        var review = await TwoBursts();
        await review.ToggleKeepCommand.ExecuteAsync(Items(review)[0]);
        File.Delete(_h.Archived("a.jpg"));

        await review.LoadAsync();

        Assert.True(Items(review)[0].IsMissing);
        Assert.Equal((0, 3), (review.KeptCount, review.RemoveCount));
    }

    [Fact]
    public async Task Switching_language_relabels_without_reloading()
    {
        var review = await TwoBursts();
        var items = Items(review);
        var chinese = review.SelectedText;

        Translator.Instance.SetLanguage(AppLanguages.English);

        Assert.NotEqual(chinese, review.SelectedText);
        Assert.Equal(items, Items(review));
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
