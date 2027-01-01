using System.Globalization;
using CatToolBox.Core.Photos;
using MetadataExtractor;
using MetadataExtractor.Formats.Exif;
using MetadataExtractor.Formats.Jpeg;
using Directory = MetadataExtractor.Directory;

namespace CatToolBox.Infrastructure.Photos;

public sealed class PhotoInfoReader : IPhotoInfoReader
{
    public PhotoInfo Read(string path)
    {
        var info = new PhotoInfo();
        try
        {
            info = info with { Size = Bytes(new FileInfo(path).Length) };
            var directories = ImageMetadataReader.ReadMetadata(path);
            var ifd0 = directories.OfType<ExifIfd0Directory>().FirstOrDefault();
            var exif = directories.OfType<ExifSubIfdDirectory>().FirstOrDefault();
            info = info with
            {
                Camera = Join(ifd0?.GetString(ExifDirectoryBase.TagMake), ifd0?.GetString(ExifDirectoryBase.TagModel)),
                Dimensions = Pixels(directories, exif),
            };
            if (exif is null)
                return info;

            var taken = exif.TryGetDateTime(ExifDirectoryBase.TagDateTimeOriginal, out var when) ? when.ToString("yyyy/MM/dd HH:mm:ss", CultureInfo.InvariantCulture) : "";
            var seconds = Number(exif, ExifDirectoryBase.TagExposureTime);
            var aperture = Number(exif, ExifDirectoryBase.TagFNumber);
            var focal = Number(exif, ExifDirectoryBase.TagFocalLength);
            return info with
            {
                Taken = taken,
                Lens = exif.GetString(ExifDirectoryBase.TagLensModel)?.Trim() ?? "",
                Iso = exif.TryGetInt32(ExifDirectoryBase.TagIsoEquivalent, out var iso) && iso > 0 ? iso.ToString(CultureInfo.InvariantCulture) : "",
                Shutter = seconds is not { } s || s <= 0 ? ""
                    : s < 1 ? Text($"1/{Math.Round(1 / s)} s") : Text($"{s:0.#} s"),
                Aperture = aperture is > 0 ? Text($"f/{aperture:0.#}") : "",
                FocalLength = focal is > 0 ? Text($"{focal:0.#} mm") : "",
                Compensation = Number(exif, ExifDirectoryBase.TagExposureBias) is { } bias ? Text($"{bias:+0.#;-0.#;0} EV") : "",
            };
        }
        catch (Exception ex) when (ex is ImageProcessingException or IOException or UnauthorizedAccessException
            or ArgumentException or InvalidOperationException or OverflowException)
        {
            return info;   // what was read before the file gave up
        }
    }

    private static double? Number(Directory directory, int tag) =>
        directory.TryGetRational(tag, out var r) && r.Denominator != 0 ? (double)r.Numerator / r.Denominator : null;

    private static string Text(FormattableString value) => value.ToString(CultureInfo.InvariantCulture);

    private static string Join(params string?[] parts) =>
        string.Join(' ', parts.Select(p => p?.Trim()).Where(p => !string.IsNullOrEmpty(p)));

    private static string Pixels(IReadOnlyList<Directory> directories, ExifSubIfdDirectory? exif)
    {
        var jpeg = directories.OfType<JpegDirectory>().FirstOrDefault();
        if (jpeg is not null && jpeg.TryGetInt32(JpegDirectory.TagImageWidth, out var w) && jpeg.TryGetInt32(JpegDirectory.TagImageHeight, out var h))
            return $"{w} × {h}";
        return exif is not null && exif.TryGetInt32(ExifDirectoryBase.TagExifImageWidth, out var ew) && exif.TryGetInt32(ExifDirectoryBase.TagExifImageHeight, out var eh)
            ? $"{ew} × {eh}" : "";
    }

    private static string Bytes(long count) =>
        count < 1024 ? $"{count} B" : count < 1024 * 1024 ? Text($"{count / 1024.0:0} KB") : Text($"{count / 1048576.0:0.0} MB");
}
