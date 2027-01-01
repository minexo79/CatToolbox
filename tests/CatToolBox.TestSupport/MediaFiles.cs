using System.Buffers.Binary;
using System.Text;

namespace CatToolBox.TestSupport;

/// <summary>Builds the smallest media files that carry a capture time, so tests need no binary samples.</summary>
public static class MediaFiles
{
    public sealed record Exposure(ushort Iso, uint ShutterNumerator, uint ShutterDenominator, double FNumber, double FocalLength);

    /// <summary>A JPEG with only an EXIF block (no picture): make, model, DateTimeOriginal and optionally sub-seconds.</summary>
    public static byte[] ExifJpeg(string dateTimeOriginal, string? subSeconds = null, string make = "Cat", string model = "Cam", Exposure? exposure = null)
    {
        var ifd0 = new List<(ushort Tag, string Text)> { (0x010F, make), (0x0110, model) };
        var exif = new List<(ushort Tag, string Text)> { (0x9003, dateTimeOriginal) };
        if (subSeconds is not null)
            exif.Add((0x9291, subSeconds));

        var ifd0Size = 2 + (ifd0.Count + 1) * 12 + 4;
        var exifSize = 2 + (exif.Count + (exposure is null ? 0 : 4)) * 12 + 4;
        var exifOffset = 8 + ifd0Size;
        var dataOffset = exifOffset + exifSize;
        var data = new MemoryStream();

        using var tiff = new MemoryStream();
        var w = new BinaryWriter(tiff);
        w.Write("II"u8);
        w.Write((ushort)42);
        w.Write(8u);

        void Entry((ushort Tag, string Text) e)
        {
            var bytes = Encoding.ASCII.GetBytes(e.Text + "\0");
            w.Write(e.Tag);
            w.Write((ushort)2);   // ASCII
            w.Write((uint)bytes.Length);
            if (bytes.Length <= 4)
            {
                var inline = new byte[4];
                bytes.CopyTo(inline, 0);
                w.Write(inline);
            }
            else
            {
                w.Write((uint)(dataOffset + data.Length));
                data.Write(bytes);
            }
        }

        w.Write((ushort)(ifd0.Count + 1));
        foreach (var e in ifd0)
            Entry(e);
        w.Write((ushort)0x8769);   // pointer to the EXIF IFD
        w.Write((ushort)4);
        w.Write(1u);
        w.Write((uint)exifOffset);
        w.Write(0u);
        w.Write((ushort)(exif.Count + (exposure is null ? 0 : 4)));
        foreach (var e in exif)
            Entry(e);

        void Rational(ushort tag, uint numerator, uint denominator)
        {
            w.Write(tag);
            w.Write((ushort)5);
            w.Write(1u);
            w.Write((uint)(dataOffset + data.Length));
            data.Write(BitConverter.GetBytes(numerator));
            data.Write(BitConverter.GetBytes(denominator));
        }

        if (exposure is not null)
        {
            w.Write((ushort)0x8827);   // ISO, a SHORT kept in the entry itself
            w.Write((ushort)3);
            w.Write(1u);
            w.Write((uint)exposure.Iso);
            Rational(0x829A, exposure.ShutterNumerator, exposure.ShutterDenominator);
            Rational(0x829D, (uint)Math.Round(exposure.FNumber * 10), 10);
            Rational(0x920A, (uint)Math.Round(exposure.FocalLength * 10), 10);
        }

        w.Write(0u);
        w.Write(data.ToArray());

        var body = tiff.ToArray();
        var length = 2 + 6 + body.Length;
        return [0xFF, 0xD8, 0xFF, 0xE1, (byte)(length >> 8), (byte)length, .. "Exif\0\0"u8, .. body, 0xFF, 0xD9];
    }

    /// <summary>An MP4 holding only a movie header with the given creation time (UTC).</summary>
    public static byte[] Mp4(DateTime createdUtc)
    {
        var seconds = (uint)(createdUtc - new DateTime(1904, 1, 1)).TotalSeconds;
        var mvhd = new byte[100];
        BinaryPrimitives.WriteUInt32BigEndian(mvhd.AsSpan(4), seconds);    // after version + flags
        BinaryPrimitives.WriteUInt32BigEndian(mvhd.AsSpan(8), seconds);
        BinaryPrimitives.WriteUInt32BigEndian(mvhd.AsSpan(12), 1000);      // time scale
        return [.. Box("ftyp", [.. "isom"u8, 0, 0, 0, 0, .. "isom"u8]), .. Box("moov", Box("mvhd", mvhd))];
    }

    private static byte[] Box(string type, byte[] content)
    {
        var box = new byte[8 + content.Length];
        BinaryPrimitives.WriteUInt32BigEndian(box, (uint)box.Length);
        Encoding.ASCII.GetBytes(type).CopyTo(box, 4);
        content.CopyTo(box, 8);
        return box;
    }
}
