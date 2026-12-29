using System.Globalization;
using System.Windows;
using System.Windows.Data;

namespace CatToolBox.App.Converters;

/// <summary>True → shown; false → hidden but keeping its room.</summary>
public sealed class HiddenUnlessConverter : IValueConverter
{
    public object Convert(object value, Type targetType, object parameter, CultureInfo culture) =>
        value is true ? Visibility.Visible : Visibility.Hidden;

    public object ConvertBack(object value, Type targetType, object parameter, CultureInfo culture) => Binding.DoNothing;
}
