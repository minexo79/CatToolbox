using System.Globalization;
using System.Windows.Data;
using CatToolBox.App.Terminals;
using CatToolBox.App.ViewModels.Terminals;

namespace CatToolBox.App.Converters;

/// <summary>
/// Turns a terminal row into its parts through the page's own formatter. The third value (the format version) exists only
/// so the row is written again when the hex view, the time stamps or the language change.
/// </summary>
public sealed class RowPartsConverter : IMultiValueConverter
{
    public object? Convert(object[] values, Type targetType, object parameter, CultureInfo culture) =>
        values is [TerminalRow row, SerialMonitorViewModel vm, ..] ? vm.Parts(row) : null;

    public object[] ConvertBack(object value, Type[] targetTypes, object parameter, CultureInfo culture) =>
        throw new NotSupportedException();
}
