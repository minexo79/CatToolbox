using CatToolBox.Core.Photos;
using CatToolBox.Infrastructure.Photos;

namespace CatToolBox.Infrastructure.Tests.Photos;

public sealed class PhotoAnalysisServiceTests : IDisposable
{
    private readonly PhotoDb _db = new();
    private readonly FakeScorer _scorer = new();

    public void Dispose() => _db.Dispose();

    private PhotoAnalysisService Service() => new(_db.Repository, _scorer, new MediaDateReader());

    private PhotoSettings Here(int seconds = 2) => new() { OutputFolder = _db.Root.Paths.Root, BurstSeconds = seconds };

    private ArchivedUnit Unit(string name, int second, params string[] more)
    {
        var files = new[] { name }.Concat(more).Select(n =>
        {
            var path = Path.Combine(_db.Root.Paths.Root, n);
            File.WriteAllText(path, n);
            return path;
        });
        var unit = Assert.Single(PhotoUnitBuilder.Build(files, new PhotoSettings()).Units);
        return new ArchivedUnit(unit, new CaptureInfo(new DateTime(2026, 12, 25, 10, 0, second), false, "cam"));
    }

    [Fact]
    public async Task An_unchanged_photo_is_not_scored_again()
    {
        var units = new[] { Unit("a.jpg", 0), Unit("b.jpg", 1) };
        await Service().AnalyzeAsync(units);
        await Service().AnalyzeAsync(units);
        Assert.Equal(2, _scorer.Calls);

        File.AppendAllText(units[0].Unit.Jpeg!.Path, "changed");
        await Service().AnalyzeAsync(units);
        Assert.Equal(3, _scorer.Calls);
    }

    [Fact]
    public async Task A_raw_without_jpg_and_an_unreadable_jpg_are_reported_as_unanalyzable_and_videos_are_ignored()
    {
        _scorer.Unreadable = "bad.jpg";

        var summary = await Service().AnalyzeAsync([Unit("r.cr2", 0), Unit("bad.jpg", 1), Unit("m.mp4", 2), Unit("good.jpg", 3)]);

        Assert.Equal(["r.cr2", "bad.jpg"], summary.Unanalyzable.Select(Path.GetFileName));
        Assert.Equal(["bad.jpg", "good.jpg"], Assert.Single(await Service().GroupsAsync(Here())).Paths.Select(Path.GetFileName));
    }

    [Fact]
    public async Task Cancelling_keeps_what_is_already_scored()
    {
        using var cancel = new CancellationTokenSource();
        _scorer.OnScore = () => cancel.Cancel();

        var summary = await Service().AnalyzeAsync([Unit("a.jpg", 0), Unit("b.jpg", 1)], ct: cancel.Token);

        Assert.True(summary.Cancelled);
        Assert.Single(await _db.Repository.PhotosAsync());
    }

    [Fact]
    public async Task Regrouping_scores_nothing_keeps_the_marks_and_leaves_reviewed_photos_out()
    {
        var units = new[] { Unit("a.jpg", 0), Unit("b.jpg", 5) };
        await Service().AnalyzeAsync(units);
        var first = units[0].Unit.Jpeg!.Path;
        Assert.Empty(await Service().GroupsAsync(Here()));
        await _db.Repository.SetMarksAsync([first], PhotoMark.Delete);

        // Marked for removal: still shown, even now that nothing is close enough to make a burst.
        Assert.Equal(first, Assert.Single(Assert.Single(await Service().GroupsAsync(Here())).Paths));
        Assert.Equal(2, Assert.Single(await Service().GroupsAsync(Here(5))).Paths.Count);
        Assert.Equal(2, _scorer.Calls);
        Assert.Equal(PhotoMark.Delete, (await _db.Repository.PhotosAsync()).Single(p => p.Path == first).Mark);

        Assert.Empty(await Service().GroupsAsync(Here(5) with { OutputFolder = Path.Combine(_db.Root.Paths.Root, "elsewhere") }));
        await _db.Repository.SetReviewedAsync([first], Guid.NewGuid());
        Assert.Empty(await Service().GroupsAsync(Here(5)));
    }

    private sealed class FakeScorer : ISharpnessScorer
    {
        public int Calls;
        public string? Unreadable;
        public Action? OnScore;

        public double? Score(string jpegPath)
        {
            Calls++;
            OnScore?.Invoke();
            return Path.GetFileName(jpegPath) == Unreadable ? null : 100;
        }
    }
}
