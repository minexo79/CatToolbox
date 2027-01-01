using CatToolBox.Core.Photos;
using CatToolBox.Infrastructure.Photos;
using CatToolBox.TestSupport;

namespace CatToolBox.Infrastructure.Tests.Photos;

public sealed class PhotoInfoReaderTests
{
    private static PhotoInfo Read(byte[] bytes)
    {
        var path = Path.GetTempFileName();
        try
        {
            File.WriteAllBytes(path, bytes);
            return new PhotoInfoReader().Read(path);
        }
        finally
        {
            File.Delete(path);
        }
    }

    [Fact]
    public void Reads_when_with_what_and_how_it_was_taken()
    {
        var info = Read(MediaFiles.ExifJpeg("2026:12:25 10:00:05", make: "Sony", model: "A7", exposure: new(200, 1, 1600, 5.6, 17.4)));

        Assert.Equal("2026/12/25 10:00:05", info.Taken);
        Assert.Equal("Sony A7", info.Camera);
        Assert.Equal("200", info.Iso);
        Assert.Equal("1/1600 s", info.Shutter);
        Assert.Equal("f/5.6", info.Aperture);
        Assert.Equal("17.4 mm", info.FocalLength);
        Assert.NotEqual("", info.Size);
    }

    [Fact]
    public void Leaves_missing_values_empty()
    {
        var info = Read(MediaFiles.ExifJpeg("2026:12:25 10:00:00"));

        Assert.Equal("", info.Iso);
        Assert.Equal("", info.Shutter);
        Assert.Equal("", info.Lens);
    }

    [Fact]
    public void A_file_that_is_not_a_picture_still_has_its_size()
    {
        var info = Read([1, 2, 3]);

        Assert.Equal("", info.Camera);
        Assert.Equal("3 B", info.Size);
    }
}
