using CatToolBox.Core.Photos;

namespace CatToolBox.Core.Tests.Photos;

public sealed class ArchivePlannerTests
{
    private const string Out = @"D:\out";
    private static readonly CaptureInfo Christmas = new(new DateTime(2026, 12, 25, 23, 59, 59), false, "cam");

    private static PhotoUnit Unit(params string[] paths) =>
        Assert.Single(PhotoUnitBuilder.Build(paths, new PhotoSettings()).Units);

    private static ArchivePlan Plan(PhotoUnit unit, CaptureInfo info, string[]? taken = null, string[]? identical = null) =>
        ArchivePlanner.Plan(unit, info, Out,
            exists: p => taken?.Contains(p) == true,
            sameContent: (_, target) => identical?.Contains(target) == true);

    [Fact]
    public void Photos_and_videos_go_into_the_dated_folder()
    {
        var photo = Plan(Unit(@"C:\s\IMG_1.jpg", @"C:\s\IMG_1.cr2"), Christmas);
        var video = Plan(Unit(@"C:\s\M.mp4"), Christmas);

        Assert.Equal([@"D:\out\261225\照片\IMG_1.jpg", @"D:\out\261225\照片\IMG_1.cr2"], photo.Moves.Select(m => m.Target));
        Assert.Equal(@"D:\out\261225\影片\M.mp4", Assert.Single(video.Moves).Target);
        Assert.False(photo.Duplicate);
    }

    [Fact]
    public void Midnight_starts_a_new_folder()
    {
        var next = Christmas with { Local = new DateTime(2026, 12, 26) };

        Assert.StartsWith(@"D:\out\261226\", Assert.Single(Plan(Unit(@"C:\s\a.jpg"), next).Moves).Target);
    }

    [Fact]
    public void A_different_file_under_one_of_the_names_suffixes_the_whole_unit()
    {
        var plan = Plan(Unit(@"C:\s\IMG_1.jpg", @"C:\s\IMG_1.cr2", @"C:\s\IMG_1.CR2.xmp"), Christmas,
            taken: [@"D:\out\261225\照片\IMG_1.cr2"]);

        Assert.Equal(["IMG_1_1.jpg", "IMG_1_1.cr2", "IMG_1_1.CR2.xmp"], plan.Moves.Select(m => Path.GetFileName(m.Target)));
    }

    [Fact]
    public void An_identical_unit_is_a_duplicate_and_moves_nothing()
    {
        string[] there = [@"D:\out\261225\照片\IMG_1.jpg", @"D:\out\261225\照片\IMG_1.cr2"];

        var plan = Plan(Unit(@"C:\s\IMG_1.jpg", @"C:\s\IMG_1.cr2"), Christmas, taken: there, identical: there);

        Assert.True(plan.Duplicate);
        Assert.Empty(plan.Moves);
    }

    [Fact]
    public void An_identical_jpg_with_a_new_raw_is_not_a_duplicate()
    {
        string[] there = [@"D:\out\261225\照片\IMG_1.jpg"];

        var plan = Plan(Unit(@"C:\s\IMG_1.jpg", @"C:\s\IMG_1.cr2"), Christmas, taken: there, identical: there);

        Assert.False(plan.Duplicate);
        Assert.Equal(["IMG_1_1.jpg", "IMG_1_1.cr2"], plan.Moves.Select(m => Path.GetFileName(m.Target)));
    }

    [Theory]
    [InlineData("trip.final.jpg", "trip.final.xmp", "trip.final_1.jpg", "trip.final_1.xmp")]
    [InlineData("IMG.2.CR2", "IMG.2.CR2.xmp", "IMG.2_1.CR2", "IMG.2_1.CR2.xmp")]
    public void A_dot_in_the_name_does_not_split_a_unit_when_it_gets_a_suffix(string file, string sidecar, string newFile, string newSidecar)
    {
        var unit = new PhotoUnit([new UnitFile(file, MediaKind.Photo), new UnitFile(sidecar, MediaKind.Sidecar)]);
        var taken = Path.Combine("nowhere", file);

        var plan = ArchivePlanner.PlanInto(unit, "nowhere", p => p == taken, (_, _) => false);

        Assert.Equal([Path.Combine("nowhere", newFile), Path.Combine("nowhere", newSidecar)], plan.Moves.Select(m => m.Target));
    }
}
