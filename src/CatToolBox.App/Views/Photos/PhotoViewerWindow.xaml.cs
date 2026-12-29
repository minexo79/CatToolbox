using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using CatToolBox.App.Converters;
using CatToolBox.App.Localization;

namespace CatToolBox.App.Views.Photos;

/// <summary>
/// One photo, large, to see whether it is sharp. A click switches between fit and full size (one picture pixel on one
/// screen pixel, whatever DPI the file claims), around the point clicked; dragging moves it; Esc closes.
/// </summary>
public partial class PhotoViewerWindow : Window
{
    private Point? _pressed;
    private Point _last;
    private bool _dragged;

    public PhotoViewerWindow(string path)
    {
        InitializeComponent();
        Title = $"{Path.GetFileName(path)} — {Translator.Instance.Get("Photo.Viewer.Hint")}";
        Picture.Source = PhotoImageConverter.Load(path, 0);
        KeyDown += (_, e) =>
        {
            if (e.Key == Key.Escape)
                Close();
        };
    }

    private bool FullSize => Picture.Stretch == Stretch.Fill;

    /// <param name="at">The point of the fitted picture to bring to the middle; null for its centre.</param>
    internal void ToggleSize(Point? at = null)
    {
        if (Picture.Source is not BitmapSource source)
            return;

        if (FullSize)
        {
            Picture.Stretch = Stretch.Uniform;
            Picture.Width = Picture.Height = double.NaN;
            Scroller.HorizontalScrollBarVisibility = Scroller.VerticalScrollBarVisibility = ScrollBarVisibility.Disabled;
            return;
        }

        // Where in the picture, as a fraction, taken before it changes size.
        var x = at is { } p && Picture.ActualWidth > 0 ? p.X / Picture.ActualWidth : 0.5;
        var y = at is { } q && Picture.ActualHeight > 0 ? q.Y / Picture.ActualHeight : 0.5;
        var dpi = VisualTreeHelper.GetDpi(this);
        Picture.Stretch = Stretch.Fill;
        Picture.Width = source.PixelWidth / dpi.DpiScaleX;
        Picture.Height = source.PixelHeight / dpi.DpiScaleY;
        Scroller.HorizontalScrollBarVisibility = Scroller.VerticalScrollBarVisibility = ScrollBarVisibility.Auto;
        Scroller.UpdateLayout();
        Scroller.ScrollToHorizontalOffset(x * Picture.Width - Scroller.ViewportWidth / 2);
        Scroller.ScrollToVerticalOffset(y * Picture.Height - Scroller.ViewportHeight / 2);
    }

    /// <summary>The picture follows the pointer.</summary>
    internal void Pan(Vector drag)
    {
        Scroller.ScrollToHorizontalOffset(Scroller.HorizontalOffset - drag.X);
        Scroller.ScrollToVerticalOffset(Scroller.VerticalOffset - drag.Y);
    }

    private void OnPress(object sender, MouseButtonEventArgs e)
    {
        _pressed = _last = e.GetPosition(this);
        _dragged = false;
        Picture.CaptureMouse();
    }

    private void OnDrag(object sender, MouseEventArgs e)
    {
        if (_pressed is not { } start || !FullSize)
            return;
        var now = e.GetPosition(this);
        // A shaky click is still a click.
        _dragged |= Math.Abs(now.X - start.X) > SystemParameters.MinimumHorizontalDragDistance
                    || Math.Abs(now.Y - start.Y) > SystemParameters.MinimumVerticalDragDistance;
        if (!_dragged)
            return;
        Pan(now - _last);
        _last = now;
    }

    private void OnRelease(object sender, MouseButtonEventArgs e)
    {
        if (_pressed is null)
            return;   // the release of the click that opened the window
        _pressed = null;
        Picture.ReleaseMouseCapture();
        if (!_dragged)
            ToggleSize(e.GetPosition(Picture));
    }
}
