using System.Globalization;
using System.Windows.Data;
using System.Windows.Media;
using CatToolBox.App.Messages;
using CatToolBox.Core.Enums;

namespace CatToolBox.App.Converters;

/// <summary>Priority → Chinese label.</summary>
public sealed class PriorityNameConverter : IValueConverter
{
    public object Convert(object value, Type targetType, object parameter, CultureInfo culture) =>
        value is Priority p ? Choices.Name(p) : "";

    public object ConvertBack(object value, Type targetType, object parameter, CultureInfo culture) => Binding.DoNothing;
}

/// <summary>Priority → badge colour (red / orange / blue / grey).</summary>
public sealed class PriorityBrushConverter : IValueConverter
{
    public object Convert(object value, Type targetType, object parameter, CultureInfo culture) => value switch
    {
        Priority.Urgent => Frozen("#E5534B"),
        Priority.High => Frozen("#F0A030"),
        Priority.Normal => Frozen("#5B8DEF"),
        _ => Frozen("#7D8590"),
    };

    public object ConvertBack(object value, Type targetType, object parameter, CultureInfo culture) => Binding.DoNothing;

    private static Brush Frozen(string hex)
    {
        var brush = (SolidColorBrush)new BrushConverter().ConvertFromString(hex)!;
        brush.Freeze();
        return brush;
    }
}

/// <summary>"#RRGGBB" → brush (category colour dot). Invalid values fall back to grey.</summary>
public sealed class HexBrushConverter : IValueConverter
{
    public object Convert(object value, Type targetType, object parameter, CultureInfo culture)
    {
        try { return new SolidColorBrush((Color)ColorConverter.ConvertFromString(value as string ?? "#7D8590")); }
        catch (FormatException) { return Brushes.Gray; }
    }

    public object ConvertBack(object value, Type targetType, object parameter, CultureInfo culture) => Binding.DoNothing;
}

/// <summary>null or empty text → Collapsed, anything else → Visible (hides empty hashtag chips).</summary>
public sealed class NullOrEmptyToVisibilityConverter : IValueConverter
{
    public object Convert(object value, Type targetType, object parameter, CultureInfo culture) =>
        value is null || (value is string s && string.IsNullOrWhiteSpace(s))
            ? System.Windows.Visibility.Collapsed
            : System.Windows.Visibility.Visible;

    public object ConvertBack(object value, Type targetType, object parameter, CultureInfo culture) => Binding.DoNothing;
}

/// <summary>DateTimeOffset? → "MM/dd" in local time, empty when there is none.</summary>
public sealed class ShortDateConverter : IValueConverter
{
    public object Convert(object value, Type targetType, object parameter, CultureInfo culture) =>
        value is DateTimeOffset d ? d.LocalDateTime.ToString("MM/dd", culture) : "";

    public object ConvertBack(object value, Type targetType, object parameter, CultureInfo culture) => Binding.DoNothing;
}
