using CatToolBox.Core.Photos;

namespace CatToolBox.Core.Tests.Photos;

public sealed class PhotoUnitBuilderTests
{
    private static UnitBuildResult Build(params string[] paths) => PhotoUnitBuilder.Build(paths, new PhotoSettings());

    [Fact]
    public void Jpg_raw_and_sidecar_of_one_name_are_one_unit_whatever_their_case()
    {
        var result = Build(@"C:\a\IMG_1.JPG", @"C:\a\img_1.cr2", @"C:\a\IMG_1.CR2.xmp");

        var unit = Assert.Single(result.Units);
        Assert.Equal(3, unit.Files.Count);
        Assert.Equal(@"C:\a\IMG_1.JPG", unit.Jpeg!.Path);
        Assert.False(unit.IsVideo);
        Assert.Empty(result.Unrecognized);
    }

    [Fact]
    public void The_same_name_in_two_folders_is_two_units()
    {
        Assert.Equal(2, Build(@"C:\a\IMG_1.jpg", @"C:\b\IMG_1.jpg").Units.Count);
    }

    [Fact]
    public void A_video_is_its_own_unit_and_the_sidecar_follows_the_photo()
    {
        var result = Build(@"C:\a\IMG_1.jpg", @"C:\a\IMG_1.mp4", @"C:\a\IMG_1.xmp");

        Assert.Equal(2, result.Units.Count);
        Assert.Contains(result.Units.Single(u => !u.IsVideo).Files, f => f.Kind == MediaKind.Sidecar);
        Assert.Single(result.Units.Single(u => u.IsVideo).Files);
    }

    [Fact]
    public void Unknown_files_and_a_lone_sidecar_are_reported_not_grouped()
    {
        var result = Build(@"C:\a\x.heic", @"C:\a\y.txt", @"C:\a\z.xmp", @"C:\a\noextension");

        Assert.Empty(result.Units);
        Assert.Equal(4, result.Unrecognized.Count);
    }

    [Fact]
    public void A_raw_without_jpg_is_a_unit_without_a_jpg()
    {
        Assert.Null(Assert.Single(Build(@"C:\a\IMG_2.arw").Units).Jpeg);
    }
}
