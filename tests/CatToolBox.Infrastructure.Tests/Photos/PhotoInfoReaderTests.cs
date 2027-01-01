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
        var info = Read(MediaFiles.ExifJpeg("2026:12:25 10:00:05", exposure: new(200, 1, 1600, 5.6, 17.4)));

        Assert.Equal("2026/12/25 10:00:05", info.Taken);
        Assert.Equal("200", info.Iso);
        Assert.Equal("1/1600 s", info.Shutter);
        Assert.Equal("f/5.6", info.Aperture);
        Assert.Equal("17.4 mm", info.FocalLength);
    }

    [Fact]
    public void Leaves_missing_values_empty()
    {
        var info = Read(MediaFiles.ExifJpeg("2026:12:25 10:00:00"));

        Assert.Equal("", info.Iso);
        Assert.Equal("", info.Shutter);
    }

    [Fact]
    public void A_file_that_is_not_a_picture_says_nothing()
    {
        var info = Read([1, 2, 3]);

        Assert.Equal(new PhotoInfo(), info);
    }
}
