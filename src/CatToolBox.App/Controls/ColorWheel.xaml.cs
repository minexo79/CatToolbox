using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using CatToolBox.App.Colors;

namespace CatToolBox.App.Controls;

/// <summary>
/// A colour wheel: pick hue and saturation on the disc, brightness with the slider. Its only job is to turn
/// the user's gestures into <see cref="Color"/> (the maths lives in <see cref="ColorMath"/>).
///
/// Flow:
///   mouse down / drag on the disc → <see cref="PickAt"/> → hue + saturation → <see cref="Commit"/> → Color changes
///   brightness slider moves        → value                → <see cref="Commit"/> → Color changes
///   Color is set from outside      → hue/saturation/value are read back from it and the thumb moves (no event)
/// ModernWpf 0.9.6 ships no colour picker, hence this small control. 色輪：拖曳選色相與飽和度，滑桿選明度。
/// </summary>
public partial class ColorWheel : UserControl
{
    public const double Diameter = 200;

    public static readonly DependencyProperty ColorProperty = DependencyProperty.Register(
        nameof(Color), typeof(Color), typeof(ColorWheel),
        new FrameworkPropertyMetadata(System.Windows.Media.Colors.White, FrameworkPropertyMetadataOptions.BindsTwoWayByDefault, OnColorChanged));

    private static readonly BitmapSource WheelBitmap = BuildWheelBitmap();

    private double _hue, _saturation, _value = 1;
    private bool _updating;

    public ColorWheel()
    {
        InitializeComponent();
        WheelImage.Source = WheelBitmap;

        Surface.MouseLeftButtonDown += (_, e) => { Surface.CaptureMouse(); PickAt(e.GetPosition(Surface)); };
        Surface.MouseMove += (_, e) => { if (Surface.IsMouseCaptured) PickAt(e.GetPosition(Surface)); };
        Surface.MouseLeftButtonUp += (_, _) => Surface.ReleaseMouseCapture();
        Brightness.ValueChanged += (_, e) => { if (!_updating) { _value = e.NewValue; Commit(); } };

        ReadFrom(Color);
    }

    public Color Color
    {
        get => (Color)GetValue(ColorProperty);
        set => SetValue(ColorProperty, value);
    }

    /// <summary>Picks hue and saturation at a point of the disc (relative to its top-left corner).</summary>
    public void PickAt(Point point)
    {
        var radius = Diameter / 2;
        (_hue, _saturation) = ColorMath.FromPosition(point.X - radius, point.Y - radius, radius);
        Commit();
    }

    private static void OnColorChanged(DependencyObject d, DependencyPropertyChangedEventArgs e)
    {
        var wheel = (ColorWheel)d;
        if (!wheel._updating)
            wheel.ReadFrom((Color)e.NewValue);
    }

    // The colour came from outside (e.g. a typed hex value): follow it. A grey or black colour has no meaningful
    // hue / saturation, so those keep their previous value and the thumb does not jump around.
    private void ReadFrom(Color color)
    {
        var (h, s, v) = ColorMath.ToHsv(color);
        if (s > 0 && v > 0) _hue = h;
        if (v > 0) _saturation = s;
        _value = v;
        UpdateVisuals();
    }

    private void Commit()
    {
        _updating = true;
        Color = ColorMath.FromHsv(_hue, _saturation, _value);
        _updating = false;
        UpdateVisuals();
    }

    private void UpdateVisuals()
    {
        var radius = Diameter / 2;
        var (x, y) = ColorMath.ToPosition(_hue, _saturation, radius);
        Thumb.Margin = new Thickness(radius + x - Thumb.Width / 2, radius + y - Thumb.Height / 2, 0, 0);
        Thumb.Fill = new SolidColorBrush(ColorMath.FromHsv(_hue, _saturation, _value));
        Dimmer.Opacity = 1 - _value;

        _updating = true;
        Brightness.Value = _value;
        _updating = false;
    }

    // The disc at full brightness, drawn once for every wheel: hue from the angle, saturation from the distance.
    private static BitmapSource BuildWheelBitmap()
    {
        var size = (int)Diameter;
        var radius = Diameter / 2;
        var pixels = new byte[size * size * 4];

        for (var y = 0; y < size; y++)
        for (var x = 0; x < size; x++)
        {
            double dx = x + 0.5 - radius, dy = y + 0.5 - radius;
            var distance = Math.Sqrt(dx * dx + dy * dy);
            if (distance > radius)
                continue;

            var (h, s) = ColorMath.FromPosition(dx, dy, radius);
            var c = ColorMath.FromHsv(h, s, 1);
            var alpha = distance <= radius - 1 ? 255 : (byte)(255 * (radius - distance)); // a soft 1 px rim
            var i = (y * size + x) * 4;
            pixels[i] = c.B;
            pixels[i + 1] = c.G;
            pixels[i + 2] = c.R;
            pixels[i + 3] = (byte)alpha;
        }

        var bitmap = BitmapSource.Create(size, size, 96, 96, PixelFormats.Bgra32, null, pixels, size * 4);
        bitmap.Freeze();
        return bitmap;
    }
}
