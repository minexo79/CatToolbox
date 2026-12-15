using System.ComponentModel;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using CatToolBox.App.Colors;

namespace CatToolBox.App.Controls;

/// <summary>
/// A "#RRGGBB" value shown as a swatch (opens the <see cref="ColorWheel"/>) plus a text box. It keeps the three in sync:
///   wheel picked  → <see cref="Hex"/> = "#RRGGBB"
///   Hex changed   → swatch repainted, wheel moved (only when the text is a valid colour; half-typed text is left alone).
/// The wheel sits in a popup, which is outside the normal element tree, so it is wired here in code rather than by bindings.
/// </summary>
public partial class ColorField : UserControl
{
    public static readonly DependencyProperty HexProperty = DependencyProperty.Register(
        nameof(Hex), typeof(string), typeof(ColorField),
        new FrameworkPropertyMetadata("#5B8DEF", FrameworkPropertyMetadataOptions.BindsTwoWayByDefault, OnHexChanged));

    public ColorField()
    {
        InitializeComponent();
        DependencyPropertyDescriptor.FromProperty(ColorWheel.ColorProperty, typeof(ColorWheel))
            .AddValueChanged(Wheel, (_, _) => OnWheelColorChanged());
        ShowHex();
    }

    public string Hex
    {
        get => (string)GetValue(HexProperty);
        set => SetValue(HexProperty, value);
    }

    /// <summary>The wheel inside the flyout (exposed so the smoke run can drive it).</summary>
    internal ColorWheel WheelControl => Wheel;

    /// <summary>The swatch rectangle (exposed for tests).</summary>
    public System.Windows.Shapes.Rectangle SwatchControl => Swatch;

    private static void OnHexChanged(DependencyObject d, DependencyPropertyChangedEventArgs e) => ((ColorField)d).ShowHex();

    private void OnOpenerClick(object sender, RoutedEventArgs e) => WheelPopup.IsOpen = !WheelPopup.IsOpen;

    private void ShowHex()
    {
        if (!ColorMath.TryParseHex(Hex, out var color))
            return;

        Swatch.Fill = new SolidColorBrush(color);
        if (Wheel.Color != color)
            Wheel.Color = color;
    }

    private void OnWheelColorChanged()
    {
        var hex = ColorMath.ToHex(Wheel.Color);
        if (!string.Equals(Hex, hex, StringComparison.OrdinalIgnoreCase))
            Hex = hex;
    }
}
