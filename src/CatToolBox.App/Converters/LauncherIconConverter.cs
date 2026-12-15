using System.Globalization;
using System.Windows.Data;
using FontAwesome.Sharp;

namespace CatToolBox.App.Converters;

/// <summary>Maps a Pi icon name (see LauncherViewModel.Icons) to the FontAwesome icon drawn on the card.</summary>
public sealed class LauncherIconConverter : IValueConverter
{
    public object Convert(object value, Type targetType, object parameter, CultureInfo culture) => (value as string) switch
    {
        "calc" => IconChar.Calculator, "calendar" => IconChar.CalendarDays, "camera" => IconChar.Camera, "chat" => IconChar.Comment,
        "clock" => IconChar.Clock, "cloud" => IconChar.Cloud, "gamepad" => IconChar.Gamepad, "gear" => IconChar.Gear,
        "globe" => IconChar.Globe, "home" => IconChar.House, "key" => IconChar.Key, "lan" => IconChar.Sitemap,
        "monitor" => IconChar.Desktop, "moon" => IconChar.Moon, "music" => IconChar.Music, "note" => IconChar.NoteSticky,
        "palette" => IconChar.Palette, "play" => IconChar.Play, "power" => IconChar.PowerOff, "server" => IconChar.Server,
        "sun" => IconChar.Sun, "timer" => IconChar.Stopwatch, "volume" => IconChar.VolumeHigh,
        _ => IconChar.Grip,
    };

    public object ConvertBack(object value, Type targetType, object parameter, CultureInfo culture) => throw new NotSupportedException();
}
