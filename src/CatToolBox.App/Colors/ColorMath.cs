using System.Globalization;
using System.Windows.Media;

namespace CatToolBox.App.Colors;

/// <summary>
/// The pure colour maths behind the colour wheel (no UI, fully unit-tested).
///
/// The wheel maps a point inside a circle to a hue and a saturation:
///   angle around the centre → hue (0° = to the right, 90° = up, counter-clockwise, like the unit circle)
///   distance from the centre → saturation (centre 0, rim 1)
/// The brightness (value) comes from a separate slider. 色輪：角度 = 色相、離圓心距離 = 飽和度；明度另由滑桿決定。
/// </summary>
public static class ColorMath
{
    /// <summary>Colour → (hue 0–360, saturation 0–1, value 0–1).</summary>
    public static (double H, double S, double V) ToHsv(Color c)
    {
        double r = c.R / 255.0, g = c.G / 255.0, b = c.B / 255.0;
        var max = Math.Max(r, Math.Max(g, b));
        var min = Math.Min(r, Math.Min(g, b));
        var delta = max - min;

        double h;
        if (delta == 0) h = 0;
        else if (max == r) h = 60 * (((g - b) / delta) % 6);
        else if (max == g) h = 60 * (((b - r) / delta) + 2);
        else h = 60 * (((r - g) / delta) + 4);
        if (h < 0) h += 360;

        return (h, max == 0 ? 0 : delta / max, max);
    }

    /// <summary>(hue, saturation, value) → opaque colour. Inputs are clamped (hue wraps around).</summary>
    public static Color FromHsv(double h, double s, double v)
    {
        h = ((h % 360) + 360) % 360;
        s = Math.Clamp(s, 0, 1);
        v = Math.Clamp(v, 0, 1);

        var c = v * s;
        var x = c * (1 - Math.Abs((h / 60) % 2 - 1));
        var m = v - c;
        var (r, g, b) = (int)(h / 60) switch
        {
            0 => (c, x, 0.0),
            1 => (x, c, 0.0),
            2 => (0.0, c, x),
            3 => (0.0, x, c),
            4 => (x, 0.0, c),
            _ => (c, 0.0, x),
        };
        return Color.FromRgb(ToByte(r + m), ToByte(g + m), ToByte(b + m));
    }

    /// <summary>A point relative to the wheel's centre (y grows downwards) → (hue, saturation); outside the circle counts as the rim.</summary>
    public static (double H, double S) FromPosition(double dx, double dy, double radius)
    {
        var distance = Math.Sqrt(dx * dx + dy * dy);
        var saturation = radius <= 0 ? 0 : Math.Min(distance / radius, 1);
        var hue = distance == 0 ? 0 : Math.Atan2(-dy, dx) * 180 / Math.PI;
        return ((hue + 360) % 360, saturation);
    }

    /// <summary>The inverse of <see cref="FromPosition"/>: where the thumb sits for a hue and saturation.</summary>
    public static (double X, double Y) ToPosition(double h, double s, double radius)
    {
        var angle = h * Math.PI / 180;
        var distance = Math.Clamp(s, 0, 1) * radius;
        return (Math.Cos(angle) * distance, -Math.Sin(angle) * distance);
    }

    /// <summary>"#RRGGBB" (either case) → colour. Anything else fails without throwing.</summary>
    public static bool TryParseHex(string? text, out Color color)
    {
        color = default;
        if (text is not { Length: 7 } || text[0] != '#')
            return false;
        if (!int.TryParse(text.AsSpan(1), NumberStyles.AllowHexSpecifier, CultureInfo.InvariantCulture, out var rgb))
            return false;

        color = Color.FromRgb((byte)(rgb >> 16), (byte)(rgb >> 8), (byte)rgb);
        return true;
    }

    /// <summary>Colour → "#RRGGBB" in upper case (the alpha channel is ignored).</summary>
    public static string ToHex(Color c) => $"#{c.R:X2}{c.G:X2}{c.B:X2}";

    private static byte ToByte(double channel) => (byte)Math.Round(Math.Clamp(channel, 0, 1) * 255);
}
