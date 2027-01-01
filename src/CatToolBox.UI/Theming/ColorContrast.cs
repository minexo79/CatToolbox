using System.Windows.Media;

namespace CatToolBox.UI.Theming;

/// <summary>WCAG contrast, used to keep any accent colour readable on either theme.</summary>
public static class ColorContrast
{
    public static double Ratio(Color a, Color b)
    {
        var (x, y) = (Luminance(a), Luminance(b));
        return (Math.Max(x, y) + 0.05) / (Math.Min(x, y) + 0.05);
    }

    /// <summary>The colour itself if it stands out enough; otherwise darker or lighter, away from the background, until it does.</summary>
    public static Color EnsureContrast(Color color, Color background, double minimum = 3.0)
    {
        var step = Luminance(background) > 0.18 ? -0.02 : 0.02;
        var (hue, saturation, lightness) = ToHsl(color);
        var result = color;
        while (Ratio(result, background) < minimum && (step < 0 ? lightness > 0 : lightness < 1))
        {
            lightness = Math.Clamp(lightness + step, 0, 1);
            result = FromHsl(hue, saturation, lightness);
        }
        return result;
    }

    /// <summary>Black or white, whichever reads better on <paramref name="fill"/>.</summary>
    public static Color TextOn(Color fill) => Ratio(fill, Colors.White) >= Ratio(fill, Colors.Black) ? Colors.White : Colors.Black;

    private static double Luminance(Color c)
    {
        static double Channel(byte value)
        {
            var v = value / 255.0;
            return v <= 0.04045 ? v / 12.92 : Math.Pow((v + 0.055) / 1.055, 2.4);
        }
        return 0.2126 * Channel(c.R) + 0.7152 * Channel(c.G) + 0.0722 * Channel(c.B);
    }

    private static (double Hue, double Saturation, double Lightness) ToHsl(Color c)
    {
        double r = c.R / 255.0, g = c.G / 255.0, b = c.B / 255.0;
        var max = Math.Max(r, Math.Max(g, b));
        var min = Math.Min(r, Math.Min(g, b));
        var lightness = (max + min) / 2;
        var delta = max - min;
        if (delta == 0)
            return (0, 0, lightness);
        var saturation = delta / (1 - Math.Abs(2 * lightness - 1));
        var hue = max == r ? (g - b) / delta % 6 : max == g ? (b - r) / delta + 2 : (r - g) / delta + 4;
        return ((hue * 60 + 360) % 360, saturation, lightness);
    }

    private static Color FromHsl(double hue, double saturation, double lightness)
    {
        var chroma = (1 - Math.Abs(2 * lightness - 1)) * saturation;
        var x = chroma * (1 - Math.Abs(hue / 60 % 2 - 1));
        var (r, g, b) = hue switch
        {
            < 60 => (chroma, x, 0.0),
            < 120 => (x, chroma, 0.0),
            < 180 => (0.0, chroma, x),
            < 240 => (0.0, x, chroma),
            < 300 => (x, 0.0, chroma),
            _ => (chroma, 0.0, x),
        };
        var m = lightness - chroma / 2;
        static byte Byte(double v) => (byte)Math.Clamp(Math.Round(v * 255), 0, 255);
        return Color.FromRgb(Byte(r + m), Byte(g + m), Byte(b + m));
    }
}
