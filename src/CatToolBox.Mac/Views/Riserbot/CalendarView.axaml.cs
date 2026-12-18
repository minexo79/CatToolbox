using Avalonia.Controls;
using Avalonia.Data.Converters;
using Avalonia.Input;
using Avalonia.Interactivity;
using CatToolBox.App.ViewModels.Riserbot;
using CatToolBox.Core.Calendar;

namespace CatToolBox.Mac.Views.Riserbot;

/// <summary>Shows account settings and a preview of the event list sent to the Pi.</summary>
public partial class CalendarView : UserControl
{
    /// <summary>Initializes a new instance of the CalendarView class.</summary>
    public CalendarView() => InitializeComponent();

    /// <summary>Formats the cached Unix times in local time, excluding the end date for all-day events.</summary>
    public static readonly FuncValueConverter<CalendarEvent, string> EventTime = new(item =>
    {
        if (item is null)
            return "";
        var start = DateTimeOffset.FromUnixTimeMilliseconds(item.StartMs).LocalDateTime;
        var end = DateTimeOffset.FromUnixTimeMilliseconds(item.EndMs).LocalDateTime;
        if (item.AllDay)
        {
            var last = end.Date.AddDays(-1);
            return last <= start.Date ? $"{start:yyyy-MM-dd}" : $"{start:yyyy-MM-dd} – {last:yyyy-MM-dd}";
        }
        return start.Date == end.Date ? $"{start:yyyy-MM-dd HH:mm} – {end:HH:mm}" : $"{start:yyyy-MM-dd HH:mm} – {end:yyyy-MM-dd HH:mm}";
    });

    private void OnSecretLostFocus(object? sender, RoutedEventArgs e) => SubmitSecret();

    private void OnSecretKeyDown(object? sender, KeyEventArgs e)
    {
        if (e.Key == Key.Enter)
        {
            SubmitSecret();
            e.Handled = true;
        }
    }

    // The secret is write-only: clear the editor before handing it to the store, even if the save fails.
    private void SubmitSecret()
    {
        var secret = SecretBox.Text;
        SecretBox.Clear();
        if (secret is not null && DataContext is CalendarViewModel vm)
            vm.SaveGoogleSecret(secret);
    }
}
