using Microsoft.Extensions.Logging.Abstractions;
using CatToolBox.Core.Photos;
using CatToolBox.Infrastructure.Photos;
using CatToolBox.TestSupport;

namespace CatToolBox.Infrastructure.Tests.Photos;

public sealed class PhotoArchiveServiceTests : IDisposable
{
    private readonly PhotoDb _db = new();
    private readonly StagingScanner _scanner = new(TimeSpan.FromMilliseconds(10));
    private readonly PhotoSettings _settings;

    public PhotoArchiveServiceTests()
    {
        _settings = new PhotoSettings { StagingFolder = Make("staging"), OutputFolder = Make("out") };
    }

    public void Dispose() => _db.Dispose();

    private string Make(string relative) => Directory.CreateDirectory(Path.Combine(_db.Root.Paths.Root, relative)).FullName;

    private static string Write(string folder, string name, byte[]? bytes = null)
    {
        Directory.CreateDirectory(folder);
        var path = Path.Combine(folder, name);
        File.WriteAllBytes(path, bytes ?? MediaFiles.ExifJpeg("2026:12:25 10:00:00"));
        return path;
    }

    private PhotoArchiveService Service() => new(_scanner, new MediaDateReader(),
        new MediaArchiver(_db.Repository, TimeProvider.System, NullLogger<MediaArchiver>.Instance));

    private string Day(params string[] parts) => Path.Combine([_settings.OutputFolder, "261225", .. parts]);

    [Fact]
    public async Task Files_in_sub_folders_are_archived_by_date_and_the_rest_is_reported()
    {
        Write(Path.Combine(_settings.StagingFolder, "DCIM", "100"), "IMG_1.jpg");
        Write(Path.Combine(_settings.StagingFolder, "DCIM", "100"), "IMG_1.cr2", [1, 2, 3]);
        var other = Write(_settings.StagingFolder, "notes.txt", [1]);

        var summary = await Service().RunAsync(_settings);

        Assert.Null(summary.ErrorKey);
        Assert.Equal(1, summary.Moved);
        Assert.True(File.Exists(Day("照片", "IMG_1.jpg")));
        Assert.True(File.Exists(Day("照片", "IMG_1.cr2")));
        Assert.Equal(other, Assert.Single(summary.Unrecognized));
        var unit = Assert.Single(summary.Units);
        Assert.Equal(Day("照片", "IMG_1.jpg"), unit.Unit.Jpeg!.Path);
        Assert.Equal(new DateTime(2026, 12, 25, 10, 0, 0), unit.Info.Local);
    }

    [Fact]
    public async Task A_file_still_being_written_keeps_its_whole_unit_in_staging()
    {
        var jpg = Write(_settings.StagingFolder, "IMG_1.jpg");
        var raw = Write(_settings.StagingFolder, "IMG_1.cr2", [1, 2, 3]);
        using var writer = new FileStream(raw, FileMode.Open, FileAccess.ReadWrite, FileShare.ReadWrite);

        var summary = await Service().RunAsync(_settings);

        Assert.Equal(0, summary.Moved);
        Assert.Equal([raw], summary.Busy);
        Assert.True(File.Exists(jpg));
    }

    [Fact]
    public async Task Importing_the_same_card_again_reports_duplicates_and_leaves_them()
    {
        Write(_settings.StagingFolder, "IMG_1.jpg");
        await Service().RunAsync(_settings);
        var again = Write(_settings.StagingFolder, "IMG_1.jpg");

        var summary = await Service().RunAsync(_settings);

        Assert.Equal(again, Assert.Single(summary.Duplicates));
        Assert.True(File.Exists(again));
    }

    [Theory]
    [InlineData("", "out", PhotoFolders.NotSetKey)]
    [InlineData("staging", "nowhere", PhotoFolders.MissingKey)]
    [InlineData("staging", "staging", PhotoFolders.NestedKey)]
    [InlineData("staging", "staging/out", PhotoFolders.NestedKey)]
    public async Task Bad_folders_stop_before_anything_moves(string staging, string output, string error)
    {
        Make("staging/out");
        var root = _db.Root.Paths.Root;
        var jpg = Write(_settings.StagingFolder, "IMG_1.jpg");
        var settings = _settings with
        {
            StagingFolder = staging == "" ? "" : Path.GetFullPath(Path.Combine(root, staging)),
            OutputFolder = Path.GetFullPath(Path.Combine(root, output)),
        };

        var summary = await Service().RunAsync(settings);

        Assert.Equal(error, summary.ErrorKey);
        Assert.True(File.Exists(jpg));
    }

    [Fact]
    public async Task A_cancelled_run_keeps_the_finished_units_whole()
    {
        foreach (var n in new[] { 1, 2, 3 })
            Write(_settings.StagingFolder, $"IMG_{n}.jpg");
        using var cancel = new CancellationTokenSource();

        var summary = await Service().RunAsync(_settings, new Immediate(p => { if (p.Done == 1) cancel.Cancel(); }), cancel.Token);

        Assert.True(summary.Cancelled);
        Assert.Equal(1, summary.Moved);
        Assert.Single(Directory.GetFiles(Day("照片")));
        Assert.Equal(2, Directory.GetFiles(_settings.StagingFolder).Length);
    }

    [Fact]
    public async Task Import_copies_keeps_the_times_and_never_splits_or_overwrites_a_unit()
    {
        var card = Make("card");
        var jpg = Write(card, "IMG_1.jpg", [9, 9]);
        var raw = Write(card, "IMG_1.cr2", [8]);
        File.SetCreationTime(jpg, new DateTime(2020, 1, 1));
        Write(_settings.StagingFolder, "IMG_1.cr2", [1]);

        await _scanner.ImportAsync([jpg, raw], _settings);

        Assert.True(File.Exists(jpg));
        var copy = Path.Combine(_settings.StagingFolder, "IMG_1_1.jpg");
        Assert.Equal(new DateTime(2020, 1, 1), File.GetCreationTime(copy));
        Assert.True(File.Exists(Path.Combine(_settings.StagingFolder, "IMG_1_1.cr2")));
        Assert.Equal([1], File.ReadAllBytes(Path.Combine(_settings.StagingFolder, "IMG_1.cr2")));
    }

    [Fact]
    public async Task Importing_a_folder_keeps_its_layout()
    {
        var card = Make("card2");
        Write(Path.Combine(card, "100"), "a.jpg");

        await _scanner.ImportAsync([card], _settings);

        Assert.True(File.Exists(Path.Combine(_settings.StagingFolder, "card2", "100", "a.jpg")));
    }

    private sealed class Immediate(Action<PhotoProgress> action) : IProgress<PhotoProgress>
    {
        public void Report(PhotoProgress value) => action(value);
    }
}
