using CatToolBox.Core.Photos;
using CatToolBox.Infrastructure.Photos;
using CatToolBox.TestSupport;

namespace CatToolBox.Infrastructure.Tests.Photos;

public sealed class MediaDateReaderTests : IDisposable
{
    private readonly TempRoot _root = new();

    public void Dispose() => _root.Dispose();

    private string Write(string name, byte[] bytes)
    {
        Directory.CreateDirectory(_root.Paths.Root);
        var path = Path.Combine(_root.Paths.Root, name);
        File.WriteAllBytes(path, bytes);
        File.SetCreationTime(path, new DateTime(2020, 5, 6, 7, 8, 9));
        File.SetLastWriteTime(path, new DateTime(2019, 1, 1));
        return path;
    }

    private static CaptureInfo Read(params string[] paths) =>
        new MediaDateReader().Read(Assert.Single(PhotoUnitBuilder.Build(paths, new PhotoSettings()).Units));

    [Fact]
    public void A_jpg_gives_the_exif_time_with_sub_seconds_and_the_camera()
    {
        var info = Read(Write("a.jpg", MediaFiles.ExifJpeg("2026:12:25 23:59:59", "50", "Sony", "A7")));

        Assert.Equal(new DateTime(2026, 12, 25, 23, 59, 59, 500), info.Local);
        Assert.False(info.Uncertain);
        Assert.Equal("Sony A7", info.Camera);
    }

    [Fact]
    public void A_video_time_is_stored_as_utc_and_shown_as_local()
    {
        var utc = new DateTime(2026, 12, 25, 20, 0, 0, DateTimeKind.Utc);

        var info = Read(Write("a.mp4", MediaFiles.Mp4(utc)));

        Assert.Equal(utc.ToLocalTime(), info.Local);
        Assert.False(info.Uncertain);
    }

    [Theory]
    [InlineData("a.jpg")]   // damaged
    [InlineData("a.mts")]   // container the library cannot read
    public void Without_a_readable_time_the_creation_time_is_used_and_marked_uncertain(string name)
    {
        var info = Read(Write(name, [1, 2, 3, 4, 5]));

        Assert.Equal(new DateTime(2020, 5, 6, 7, 8, 9), info.Local);
        Assert.True(info.Uncertain);
    }

    [Fact]
    public void A_nonsense_camera_clock_counts_as_no_time()
    {
        Assert.True(Read(Write("a.jpg", MediaFiles.ExifJpeg("1970:01:01 00:00:00"))).Uncertain);
    }
}
