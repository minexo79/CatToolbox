using System.Globalization;
using System.IO;
using System.Windows.Data;
using System.Windows.Media.Imaging;

namespace CatToolBox.App.Converters;

/// <summary>
/// File path → picture, turned the way the camera held it. The parameter is the width to decode to (a thumbnail needs
/// no more); without it the full picture is loaded. The file is read into memory, so it is never kept open.
/// Null when it cannot be shown.
/// </summary>
public sealed class PhotoImageConverter : IValueConverter
{
    public object? Convert(object value, Type targetType, object parameter, CultureInfo culture) =>
        value is string path ? Load(path, int.TryParse(parameter as string, out var width) ? width : 0) : null;

    public object ConvertBack(object value, Type targetType, object parameter, CultureInfo culture) => Binding.DoNothing;

    public static BitmapSource? Load(string path, int decodeWidth)
    {
        try
        {
            using var stream = new MemoryStream(File.ReadAllBytes(path));
            var metadata = BitmapFrame.Create(stream, BitmapCreateOptions.DelayCreation, BitmapCacheOption.None).Metadata as BitmapMetadata;
            var turn = metadata?.GetQuery("System.Photo.Orientation") switch
            {
                (ushort)3 => Rotation.Rotate180,
                (ushort)6 => Rotation.Rotate90,
                (ushort)8 => Rotation.Rotate270,
                _ => Rotation.Rotate0,
            };

            stream.Position = 0;
            var image = new BitmapImage();
            image.BeginInit();
            image.CacheOption = BitmapCacheOption.OnLoad;
            image.StreamSource = stream;
            image.DecodePixelWidth = decodeWidth;
            image.Rotation = turn;
            image.EndInit();
            image.Freeze();   // built on a background thread (IsAsync binding), shown on the UI thread
            return image;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or NotSupportedException
            or ArgumentException or InvalidOperationException or System.Runtime.InteropServices.COMException)
        {
            return null;
        }
    }
}
