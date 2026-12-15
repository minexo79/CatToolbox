using System.Globalization;
using System.Text;

namespace CatToolBox.Core.Terminals;

public static class HexFormatter
{
    private const int Width = 16;

    /// <summary>One row per 16 bytes: <c>{offset:X8}  {16 × "XX "}  {ASCII}</c>.</summary>
    public static IEnumerable<string> Dump(ReadOnlySpan<byte> data)
    {
        var rows = new List<string>();
        for (var offset = 0; offset < data.Length; offset += Width)
        {
            var chunk = data.Slice(offset, Math.Min(Width, data.Length - offset));
            var sb = new StringBuilder();
            sb.Append(offset.ToString("X8", CultureInfo.InvariantCulture)).Append("  ");
            foreach (var b in chunk) sb.Append(b.ToString("X2", CultureInfo.InvariantCulture)).Append(' ');
            sb.Append(' ', (Width - chunk.Length) * 3).Append("  ");
            foreach (var b in chunk) sb.Append(b is >= 0x20 and < 0x7F ? (char)b : '.');
            rows.Add(sb.ToString());
        }

        return rows;
    }

    /// <summary>Parses hex typed by a person ("41 42 0D" or "41420D"). False for odd length, non-hex or empty input.</summary>
    public static bool TryParse(string text, out byte[] bytes)
    {
        bytes = [];
        var digits = new string(text.Where(c => !char.IsWhiteSpace(c)).ToArray());
        if (digits.Length == 0 || digits.Length % 2 != 0) return false;

        var result = new byte[digits.Length / 2];
        for (var i = 0; i < result.Length; i++)
        {
            if (!byte.TryParse(digits.AsSpan(i * 2, 2), NumberStyles.AllowHexSpecifier, CultureInfo.InvariantCulture, out result[i]))
                return false;
        }

        bytes = result;
        return true;
    }
}
