using System.Globalization;
using CatToolBox.Core.Photos;
using MetadataExtractor;
using MetadataExtractor.Formats.Avi;
using MetadataExtractor.Formats.Exif;
using MetadataExtractor.Formats.Mkv;
using MetadataExtractor.Formats.QuickTime;
using Directory = MetadataExtractor.Directory;

namespace CatToolBox.Infrastructure.Photos;

/// <summary>
/// Capture time of a unit. A JPG is asked first, then the other files; video containers store UTC. Anything unreadable
/// (MTS among them) falls back to the file's creation time, marked uncertain.
/// </summary>
public sealed class MediaDateReader : IMediaDateReader
{
    private const int EarliestPlausibleYear = 1990;

    public CaptureInfo Read(PhotoUnit unit)
    {
        var candidates = unit.Files.Where(f => f.Kind != MediaKind.Sidecar)
            .OrderByDescending(f => PhotoUnitBuilder.IsJpeg(f.Path)).ToList();
        foreach (var file in candidates)
        {
            try
            {
                var directories = ImageMetadataReader.ReadMetadata(file.Path);
                if (Time(directories) is { } time && time.Year >= EarliestPlausibleYear)
                    return new CaptureInfo(time, false, Camera(directories));
            }
            catch (Exception ex) when (ex is ImageProcessingException or IOException or UnauthorizedAccessException
                or ArgumentException or InvalidOperationException or OverflowException)
            {
                // unreadable or unsupported: try the next file
            }
        }

        return new CaptureInfo(File.GetCreationTime(candidates[0].Path), true, "");
    }

    private static DateTime? Time(IReadOnlyList<Directory> directories)
    {
        var exif = directories.OfType<ExifSubIfdDirectory>().FirstOrDefault(d => d.ContainsTag(ExifDirectoryBase.TagDateTimeOriginal));
        if (exif is not null && exif.TryGetDateTime(ExifDirectoryBase.TagDateTimeOriginal, out var taken))
        {
            var sub = exif.GetString(ExifDirectoryBase.TagSubsecondTimeOriginal)?.Trim();
            return double.TryParse("0." + sub, NumberStyles.Float, CultureInfo.InvariantCulture, out var fraction)
                ? taken.AddMilliseconds(Math.Floor(fraction * 1000))
                : taken;
        }

        foreach (var d in directories)
        {
            var (tag, isUtc) = d switch
            {
                QuickTimeMovieHeaderDirectory => (QuickTimeMovieHeaderDirectory.TagCreated, true),
                MkvSegmentDirectory => (MkvSegmentDirectory.TagDateUtc, true),
                AviDirectory => (AviDirectory.TagDateTimeOriginal, false),
                _ => (-1, false),
            };
            if (tag >= 0 && d.TryGetDateTime(tag, out var value))
                return isUtc ? DateTime.SpecifyKind(value, DateTimeKind.Utc).ToLocalTime() : value;
        }

        return null;
    }

    private static string Camera(IReadOnlyList<Directory> directories)
    {
        var ifd0 = directories.OfType<ExifIfd0Directory>().FirstOrDefault();
        var sub = directories.OfType<ExifSubIfdDirectory>().FirstOrDefault();
        return string.Join(' ', new[]
        {
            ifd0?.GetString(ExifDirectoryBase.TagMake),
            ifd0?.GetString(ExifDirectoryBase.TagModel),
            sub?.GetString(ExifDirectoryBase.TagBodySerialNumber),
        }.Select(x => x?.Trim()).Where(x => !string.IsNullOrEmpty(x)));
    }
}
