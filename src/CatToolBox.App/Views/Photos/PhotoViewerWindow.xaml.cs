using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using CatToolBox.App.Converters;

namespace CatToolBox.App.Views.Photos;

/// <summary>One photo, large. Esc closes; a click switches between fit and real size.</summary>
public partial class PhotoViewerWindow : Window
{
    public PhotoViewerWindow(string path)
    {
        InitializeComponent();
        Title = Path.GetFileName(path);
        Picture.Source = PhotoImageConverter.Load(path, 0);
        KeyDown += (_, e) =>
        {
            if (e.Key == Key.Escape)
                Close();
        };
    }

    private void OnToggleSize(object sender, MouseButtonEventArgs e)
    {
        var real = Picture.Stretch == Stretch.Uniform;
        Picture.Stretch = real ? Stretch.None : Stretch.Uniform;
        Scroller.HorizontalScrollBarVisibility = Scroller.VerticalScrollBarVisibility = real ? ScrollBarVisibility.Auto : ScrollBarVisibility.Disabled;
    }
}
