using System.Globalization;
using System.Windows.Data;
using CatToolBox.App.Terminals;
using CatToolBox.App.ViewModels.Terminals;

namespace CatToolBox.App.Converters;

/// <summary>
/// Turns a terminal row into its text through the page's own formatter. The third value (the format version) exists only
/// so the text is written again when the hex view, the time stamps or the language change.
/// </summary>
public sealed class RowTextConverter : IMultiValueConverter
{
    public object Convert(object[] values, Type targetType, object parameter, CultureInfo culture) =>
        values is [TerminalRow row, SerialMonitorViewModel vm, ..] ? vm.Format(row) : "";

    public object[] ConvertBack(object value, Type[] targetTypes, object parameter, CultureInfo culture) =>
        throw new NotSupportedException();
}
