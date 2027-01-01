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
                Shutter = seconds is not { } s || s <= 0 ? ""
                    : s < 1 ? Text($"1/{Math.Round(1 / s)} s") : Text($"{s:0.#} s"),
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

    private static double? Number(Directory directory, int tag) =>
        directory.TryGetRational(tag, out var r) && r.Denominator != 0 ? (double)r.Numerator / r.Denominator : null;

    private static string Text(FormattableString value) => value.ToString(CultureInfo.InvariantCulture);
}
