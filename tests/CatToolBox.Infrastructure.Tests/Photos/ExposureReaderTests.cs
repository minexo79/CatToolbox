using CatToolBox.Infrastructure.Photos;
using CatToolBox.TestSupport;

namespace CatToolBox.Infrastructure.Tests.Photos;

public sealed class ExposureReaderTests
{
    private static string Read(byte[] bytes)
    {
        var path = Path.GetTempFileName();
        try
        {
            File.WriteAllBytes(path, bytes);
            return new ExposureReader().Read(path);
        }
        finally
        {
            File.Delete(path);
        }
    }

    [Fact]
    public void Shows_iso_shutter_aperture_and_focal_length() => Assert.Equal("ISO 200   1/1600 s   f/5.6   17.4 mm",
        Read(MediaFiles.ExifJpeg("2026:12:25 10:00:00", exposure: new(200, 1, 1600, 5.6, 17.4))));

    [Fact]
    public void Says_nothing_for_a_picture_without_the_values() => Assert.Equal("", Read(MediaFiles.ExifJpeg("2026:12:25 10:00:00")));

    [Fact]
    public void Says_nothing_for_a_file_that_is_not_a_picture() => Assert.Equal("", Read([1, 2, 3]));
}
