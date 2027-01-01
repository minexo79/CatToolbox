using System.Globalization;
using CatToolBox.Core.Photos;
using MetadataExtractor;
using MetadataExtractor.Formats.Exif;

namespace CatToolBox.Infrastructure.Photos;

public sealed class ExposureReader : IExposureReader
{
    public string Read(string path)
    {
        try
        {
            var exif = ImageMetadataReader.ReadMetadata(path).OfType<ExifSubIfdDirectory>().FirstOrDefault();
            if (exif is null)
                return "";

            var parts = new List<string>();
            if (exif.TryGetInt32(ExifDirectoryBase.TagIsoEquivalent, out var iso) && iso > 0)
                parts.Add($"ISO {iso}");
            if (exif.TryGetRational(ExifDirectoryBase.TagExposureTime, out var time) && time.Numerator > 0 && time.Denominator > 0)
            {
                var seconds = (double)time.Numerator / time.Denominator;
                parts.Add(seconds < 1
                    ? string.Create(CultureInfo.InvariantCulture, $"1/{Math.Round(1 / seconds)} s")
                    : string.Create(CultureInfo.InvariantCulture, $"{seconds:0.#} s"));
            }

            if (exif.TryGetRational(ExifDirectoryBase.TagFNumber, out var f) && f.Numerator > 0 && f.Denominator > 0)
                parts.Add(string.Create(CultureInfo.InvariantCulture, $"f/{(double)f.Numerator / f.Denominator:0.#}"));
            if (exif.TryGetRational(ExifDirectoryBase.TagFocalLength, out var focal) && focal.Numerator > 0 && focal.Denominator > 0)
                parts.Add(string.Create(CultureInfo.InvariantCulture, $"{(double)focal.Numerator / focal.Denominator:0.#} mm"));
            return string.Join("   ", parts);
        }
        catch (Exception ex) when (ex is ImageProcessingException or IOException or UnauthorizedAccessException
            or ArgumentException or InvalidOperationException or OverflowException)
        {
            return "";
        }
    }
}
