using System.Globalization;
using System.Windows.Data;
using System.Windows.Media;
using CatToolBox.App.Colors;
using CatToolBox.App.Converters;

namespace CatToolBox.App.Tests;

public sealed class ColorTests
{
    // ---- HSV <-> RGB -------------------------------------------------------------------------------

    [Theory]
    [InlineData(255, 0, 0, 0, 1, 1)]
    [InlineData(0, 255, 0, 120, 1, 1)]
    [InlineData(0, 0, 255, 240, 1, 1)]
    [InlineData(255, 255, 255, 0, 0, 1)]
    [InlineData(0, 0, 0, 0, 0, 0)]
    [InlineData(255, 255, 0, 60, 1, 1)]
    public void TC_APP_COLOR_01_Known_colours_have_the_expected_HSV(byte r, byte g, byte b, double h, double s, double v)
    {
        var (ph, ps, pv) = ColorMath.ToHsv(Color.FromRgb(r, g, b));

        Assert.Equal(h, ph, 6);
        Assert.Equal(s, ps, 6);
        Assert.Equal(v, pv, 6);
        Assert.Equal(Color.FromRgb(r, g, b), ColorMath.FromHsv(h, s, v));
    }

    [Fact]
    public void TC_APP_COLOR_01_RGB_to_HSV_to_RGB_is_lossless_for_a_grid_of_colours()
    {
        for (var r = 0; r <= 255; r += 15)
            for (var g = 0; g <= 255; g += 15)
                for (var b = 0; b <= 255; b += 15)
                {
                    var original = Color.FromRgb((byte)r, (byte)g, (byte)b);
                    var (h, s, v) = ColorMath.ToHsv(original);
                    Assert.Equal(original, ColorMath.FromHsv(h, s, v));
                }
    }

    [Fact]
    public void TC_APP_COLOR_01_Out_of_range_input_is_clamped_and_hue_wraps()
    {
        Assert.Equal(ColorMath.FromHsv(10, 1, 1), ColorMath.FromHsv(370, 1, 1));
        Assert.Equal(ColorMath.FromHsv(350, 1, 1), ColorMath.FromHsv(-10, 1, 1));
        Assert.Equal(ColorMath.FromHsv(0, 1, 1), ColorMath.FromHsv(0, 5, 9));
        Assert.Equal(Color.FromRgb(0, 0, 0), ColorMath.FromHsv(0, 1, -3));
    }

    // ---- wheel position <-> hue / saturation --------------------------------------------------------

    [Fact]
    public void TC_APP_COLOR_02_Centre_is_saturation_zero_and_rim_is_saturation_one()
    {
        Assert.Equal(0, ColorMath.FromPosition(0, 0, 100).S);
        Assert.Equal(1, ColorMath.FromPosition(100, 0, 100).S, 9);
        Assert.Equal(0.5, ColorMath.FromPosition(0, 50, 100).S, 9);
    }

    [Theory]
    [InlineData(100, 0, 0)]     // right
    [InlineData(0, -100, 90)]   // up (screen y grows downwards)
    [InlineData(-100, 0, 180)]  // left
    [InlineData(0, 100, 270)]   // down
    public void TC_APP_COLOR_02_Angle_maps_to_hue(double dx, double dy, double hue)
    {
        Assert.Equal(hue, ColorMath.FromPosition(dx, dy, 100).H, 6);
    }

    [Fact]
    public void TC_APP_COLOR_02_Points_outside_the_circle_are_clamped_to_the_rim()
    {
        var (h, s) = ColorMath.FromPosition(300, 0, 100);

        Assert.Equal(0, h, 6);
        Assert.Equal(1, s);
    }

    [Theory]
    [InlineData(0, 0.2)]
    [InlineData(45, 0.5)]
    [InlineData(200, 1)]
    [InlineData(359, 0.75)]
    public void TC_APP_COLOR_02_Position_round_trips(double hue, double saturation)
    {
        var (x, y) = ColorMath.ToPosition(hue, saturation, 90);
        var (h, s) = ColorMath.FromPosition(x, y, 90);

        Assert.Equal(hue, h, 6);
        Assert.Equal(saturation, s, 9);
    }

    // ---- #RRGGBB -------------------------------------------------------------------------------------

    [Theory]
    [InlineData("#5B8DEF", 0x5B, 0x8D, 0xEF)]
    [InlineData("#5b8def", 0x5B, 0x8D, 0xEF)]
    [InlineData("#000000", 0, 0, 0)]
    [InlineData("#FFFFFF", 255, 255, 255)]
    public void TC_APP_COLOR_03_Valid_hex_is_parsed_in_either_case(string text, byte r, byte g, byte b)
    {
        Assert.True(ColorMath.TryParseHex(text, out var color));
        Assert.Equal(Color.FromRgb(r, g, b), color);
    }

    [Theory]
    [InlineData("red")]
    [InlineData("#12345")]
    [InlineData("#1234567")]
    [InlineData("5B8DEF")]
    [InlineData("#GGGGGG")]
    [InlineData("#+12345")]
    [InlineData("")]
    [InlineData(null)]
    public void TC_APP_COLOR_03_Invalid_hex_fails_without_throwing(string? text)
    {
        Assert.False(ColorMath.TryParseHex(text, out _));
    }

    [Fact]
    public void TC_APP_COLOR_03_Formatting_is_upper_case_and_ignores_alpha()
    {
        Assert.Equal("#5B8DEF", ColorMath.ToHex(Color.FromArgb(10, 0x5B, 0x8D, 0xEF)));
        Assert.Equal("#00000A", ColorMath.ToHex(Color.FromRgb(0, 0, 10)));
    }

    // ---- converter -----------------------------------------------------------------------------------

    [Fact]
    public void TC_APP_COLOR_04_Converter_is_two_way_consistent()
    {
        var converter = new HexColorConverter();

        var color = converter.Convert("#5b8def", typeof(Color), null!, CultureInfo.InvariantCulture);
        var text = converter.ConvertBack(color, typeof(string), null!, CultureInfo.InvariantCulture);

        Assert.Equal(Color.FromRgb(0x5B, 0x8D, 0xEF), color);
        Assert.Equal("#5B8DEF", text);
    }

    [Fact]
    public void TC_APP_COLOR_04_Half_typed_hex_leaves_the_wheel_where_it_is()
    {
        var converter = new HexColorConverter();

        Assert.Same(Binding.DoNothing, converter.Convert("#5B8", typeof(Color), null!, CultureInfo.InvariantCulture));
        Assert.Same(Binding.DoNothing, converter.Convert(null!, typeof(Color), null!, CultureInfo.InvariantCulture));
        Assert.Same(Binding.DoNothing, converter.ConvertBack("not a colour", typeof(string), null!, CultureInfo.InvariantCulture));
    }
}
