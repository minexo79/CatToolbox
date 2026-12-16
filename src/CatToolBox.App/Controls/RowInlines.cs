using System.Windows;
using System.Windows.Controls;
using System.Windows.Documents;
using System.Windows.Media;
using CatToolBox.App.Terminals;

namespace CatToolBox.App.Controls;

/// <summary><c>RowInlines.Parts</c> on a TextBlock writes a serial monitor row with its direction and time coloured, like xTools.</summary>
public static class RowInlines
{
    private static readonly Brush Rx = Frozen(0x3B, 0x8E, 0xEA);
    private static readonly Brush Tx = Frozen(0x23, 0xD1, 0x8B);
    private static readonly Brush Info = Frozen(0xCD, 0x5C, 0x5C);
    private static readonly Brush Time = Frozen(0x9A, 0x9A, 0x9A);

    public static readonly DependencyProperty PartsProperty =
        DependencyProperty.RegisterAttached("Parts", typeof(RowParts), typeof(RowInlines), new PropertyMetadata(null, OnPartsChanged));

    public static RowParts? GetParts(DependencyObject d) => (RowParts?)d.GetValue(PartsProperty);

    public static void SetParts(DependencyObject d, RowParts? value) => d.SetValue(PartsProperty, value);

    private static void OnPartsChanged(DependencyObject d, DependencyPropertyChangedEventArgs e)
    {
        if (d is not TextBlock block) return;
        block.Inlines.Clear();
        if (e.NewValue is not RowParts row) return;

        var label = row.Direction switch { RowDirection.Rx => Rx, RowDirection.Tx => Tx, _ => Info };
        block.Inlines.Add(new Run("["));
        block.Inlines.Add(new Run(row.Label) { Foreground = label });
        if (row.Time.Length > 0) block.Inlines.Add(new Run(row.Time) { Foreground = Time });
        block.Inlines.Add(new Run("] "));
        var body = new Run(row.Body);
        if (row.Direction == RowDirection.Info) body.Foreground = Info;
        block.Inlines.Add(body);
    }

    private static Brush Frozen(byte r, byte g, byte b)
    {
        var brush = new SolidColorBrush(Color.FromRgb(r, g, b));
        brush.Freeze();
        return brush;
    }
}
