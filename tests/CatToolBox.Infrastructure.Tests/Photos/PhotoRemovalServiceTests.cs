using Microsoft.Extensions.Logging.Abstractions;
using CatToolBox.Core.Photos;
using CatToolBox.Infrastructure.Photos;

namespace CatToolBox.Infrastructure.Tests.Photos;

public sealed class PhotoRemovalServiceTests : IDisposable
{
    private readonly PhotoDb _db = new();
    private readonly PhotoSettings _settings;

    public PhotoRemovalServiceTests() =>
        _settings = new PhotoSettings { OutputFolder = Path.Combine(_db.Root.Paths.Root, "out") };

    public void Dispose() => _db.Dispose();

    private PhotoRemovalService Service() => new(_db.Repository,
        new MediaArchiver(_db.Repository, TimeProvider.System, NullLogger<MediaArchiver>.Instance));

    private string Day(params string[] parts) => Path.Combine([_settings.OutputFolder, "261225", "照片", .. parts]);

    private string Removed(string name) => Path.Combine(_settings.OutputFolder, "_待刪除", "261225", "照片", name);

    private async Task<string> Photo(string name, PhotoMark mark, params string[] companions)
    {
        Directory.CreateDirectory(Day());
        foreach (var file in companions.Append(name))
            File.WriteAllText(Day(file), file);
        var path = Day(name);
        await _db.Repository.UpsertPhotoAsync(new PhotoRecord { Path = path, CapturedLocal = new DateTime(2026, 12, 25, 10, 0, 0) });
        await _db.Repository.SetMarksAsync([path], mark);
        return path;
    }

    [Fact]
    public async Task Confirming_moves_the_marked_units_and_nothing_else()
    {
        var keep = await Photo("keep.jpg", PhotoMark.Keep);
        var drop = await Photo("drop.jpg", PhotoMark.Delete, "drop.cr2", "drop.xmp");

        var summary = await Service().ConfirmAsync([keep, drop], [drop], _settings);

        Assert.Equal(1, summary.Removed);
        Assert.True(File.Exists(keep));
        Assert.All(new[] { "drop.jpg", "drop.cr2", "drop.xmp" }, n => Assert.True(File.Exists(Removed(n))));
        Assert.All(await _db.Repository.PhotosAsync(), p => Assert.NotNull(p.ReviewBatch));
    }

    [Fact]
    public async Task A_unit_that_cannot_move_stays_whole_and_stays_up_for_review()
    {
        var stuck = await Photo("stuck.jpg", PhotoMark.Delete, "stuck.cr2");
        var drop = await Photo("drop.jpg", PhotoMark.Delete);
        using var locked = new FileStream(Day("stuck.cr2"), FileMode.Open, FileAccess.Read, FileShare.None);

        var summary = await Service().ConfirmAsync([stuck, drop], [stuck, drop], _settings);

        Assert.Equal(1, summary.Removed);
        Assert.Equal(stuck, Assert.Single(summary.Failed));
        Assert.True(File.Exists(stuck));
        Assert.False(File.Exists(Removed("stuck.jpg")));
        Assert.Null((await _db.Repository.PhotosAsync()).Single(p => p.Path == stuck).ReviewBatch);
    }

    [Fact]
    public async Task A_name_already_in_the_removed_folder_gets_a_suffix_even_with_the_same_content()
    {
        Directory.CreateDirectory(Path.GetDirectoryName(Removed("a.jpg"))!);
        File.WriteAllText(Removed("a.jpg"), "a.jpg");
        var drop = await Photo("a.jpg", PhotoMark.Delete);

        await Service().ConfirmAsync([drop], [drop], _settings);

        Assert.False(File.Exists(drop));
        Assert.True(File.Exists(Removed("a_1.jpg")));
    }

    [Fact]
    public async Task A_file_moved_away_by_someone_else_is_reported_missing()
    {
        var gone = await Photo("gone.jpg", PhotoMark.Delete);
        File.Delete(gone);

        var summary = await Service().ConfirmAsync([gone], [gone], _settings);

        Assert.Equal(gone, Assert.Single(summary.Missing));
        Assert.Equal(0, summary.Removed);
    }

    [Fact]
    public async Task Undo_brings_the_files_back_with_their_marks_and_reopens_the_review()
    {
        var keep = await Photo("keep.jpg", PhotoMark.Keep);
        var drop = await Photo("drop.jpg", PhotoMark.Delete);
        await Service().ConfirmAsync([keep, drop], [drop], _settings);

        var outcomes = await Service().UndoLastAsync();

        Assert.True(Assert.Single(outcomes).Success);
        Assert.True(File.Exists(drop));
        var photos = await _db.Repository.PhotosAsync();
        Assert.All(photos, p => Assert.Null(p.ReviewBatch));
        Assert.Equal(PhotoMark.Delete, photos.Single(p => p.Path == drop).Mark);
    }

    [Fact]
    public async Task An_absent_output_folder_settles_nothing()
    {
        var drop = await Photo("a.jpg", PhotoMark.Delete);

        var summary = await Service().ConfirmAsync([drop], [drop], _settings with { OutputFolder = _settings.OutputFolder + "-unplugged" });

        Assert.Equal(PhotoFolders.MissingKey, summary.ErrorKey);
        Assert.Null(Assert.Single(await _db.Repository.PhotosAsync()).ReviewBatch);
    }

    [Theory]
    [InlineData("", PhotoFolders.NotSetKey)]
    [InlineData("out", PhotoFolders.MissingKey)]   // relative: it would land in the process folder
    public async Task An_unset_or_relative_output_folder_moves_nothing(string folder, string key)
    {
        var drop = await Photo("a.jpg", PhotoMark.Delete);

        var summary = await Service().ConfirmAsync([drop], [drop], _settings with { OutputFolder = folder });

        Assert.Equal(key, summary.ErrorKey);
        Assert.True(File.Exists(drop));
    }

    [Fact]
    public async Task Only_what_the_user_saw_listed_is_removed()
    {
        var listed = await Photo("a.jpg", PhotoMark.Delete);
        var unlisted = await Photo("b.jpg", PhotoMark.Delete);

        await Service().ConfirmAsync([listed, unlisted], [listed], _settings);

        Assert.True(File.Exists(unlisted));
    }

    [Fact]
    public async Task A_missing_file_is_not_stamped_as_reviewed()
    {
        var gone = await Photo("gone.jpg", PhotoMark.Delete);
        File.Delete(gone);

        await Service().ConfirmAsync([gone], [gone], _settings);

        Assert.Null(Assert.Single(await _db.Repository.PhotosAsync()).ReviewBatch);
    }

    [Fact]
    public async Task A_photo_whose_type_is_no_longer_listed_fails_alone()
    {
        var odd = await Photo("a.jpg", PhotoMark.Delete);
        var fine = await Photo("b.png", PhotoMark.Delete);

        var summary = await Service().ConfirmAsync([odd, fine], [odd, fine], _settings with { PhotoExtensions = "png" });

        Assert.Equal(odd, Assert.Single(summary.Failed));
        Assert.Equal(1, summary.Removed);
    }

    [Fact]
    public async Task A_photo_that_could_not_be_removed_stays_on_the_review()
    {
        var kept = await Photo("a.jpg", PhotoMark.Keep);
        var stuck = await Photo("b.jpg", PhotoMark.Delete);
        using var locked = new FileStream(stuck, FileMode.Open, FileAccess.Read, FileShare.None);

        await Service().ConfirmAsync([kept, stuck], [stuck], _settings);

        var waiting = await new PhotoAnalysisService(_db.Repository, null!, null!).GroupsAsync(_settings);
        Assert.Equal(stuck, Assert.Single(Assert.Single(waiting).Paths));
    }

    [Fact]
    public async Task Removed_photos_are_not_reviewed_again_even_without_a_stamp()
    {
        var a = await Photo("a.jpg", PhotoMark.Keep);
        var b = await Photo("b.jpg", PhotoMark.Delete);
        await Service().ConfirmAsync([a, b], [b], _settings);
        await _db.Repository.ClearReviewedAsync((await _db.Repository.PhotosAsync()).First().ReviewBatch!.Value);

        var waiting = await new PhotoAnalysisService(_db.Repository, null!, null!).GroupsAsync(_settings);

        Assert.DoesNotContain(waiting.SelectMany(g => g.Paths), x => x.Contains("_待刪除"));
    }
}
