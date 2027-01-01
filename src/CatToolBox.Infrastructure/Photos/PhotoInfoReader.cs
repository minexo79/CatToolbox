using System.Globalization;
using CatToolBox.Core.Photos;
using MetadataExtractor;
using MetadataExtractor.Formats.Exif;
using Directory = MetadataExtractor.Directory;

namespace CatToolBox.Infrastructure.Photos;

public sealed class PhotoInfoReader : IPhotoInfoReader
{
    public PhotoInfo Read(string path)
    {
        try
        {
            var exif = ImageMetadataReader.ReadMetadata(path).OfType<ExifSubIfdDirectory>().FirstOrDefault();
            if (exif is null)
                return new PhotoInfo();

            var seconds = Number(exif, ExifDirectoryBase.TagExposureTime);
            var aperture = Number(exif, ExifDirectoryBase.TagFNumber);
            var focal = Number(exif, ExifDirectoryBase.TagFocalLength);
            return new PhotoInfo
            {
                Taken = exif.TryGetDateTime(ExifDirectoryBase.TagDateTimeOriginal, out var when)
                    ? when.ToString("yyyy/MM/dd HH:mm:ss", CultureInfo.InvariantCulture) : "",
                Iso = exif.TryGetInt32(ExifDirectoryBase.TagIsoEquivalent, out var iso) && iso > 0 ? iso.ToString(CultureInfo.InvariantCulture) : "",
                Shutter = seconds is { } s && s > 0 ? ShutterText(s) : "",
                Aperture = aperture is > 0 ? Text($"f/{aperture:0.#}") : "",
                FocalLength = focal is > 0 ? Text($"{focal:0.#} mm") : "",
            };
        }
        catch (Exception ex) when (ex is ImageProcessingException or IOException or UnauthorizedAccessException
            or ArgumentException or InvalidOperationException or OverflowException)
        {
            return new PhotoInfo();
        }
    }

    // A fraction only where it names the speed (1/3, 1/1600); 0.6 s is not 1/2 s.
    private static string ShutterText(double seconds)
    {
        var below = Math.Round(1 / seconds);
        return seconds < 1 && below > 1 && Math.Abs(1 / below - seconds) < seconds * 0.05
            ? Text($"1/{below} s") : Text($"{seconds:0.#} s");
    }

    private static double? Number(Directory directory, int tag) =>
        directory.TryGetRational(tag, out var r) && r.Denominator != 0 ? (double)r.Numerator / r.Denominator : null;

    private static string Text(FormattableString value) => value.ToString(CultureInfo.InvariantCulture);
}
