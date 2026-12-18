using Avalonia.Data.Converters;
using Avalonia.Media.Imaging;
using Avalonia.Platform;
using CatToolBox.App.ViewModels;
using CatToolBox.Core.Services;

namespace CatToolBox.Mac.Views;

/// <summary>The home dashboard: counts, the cat, and shortcuts onto other pages.</summary>
public partial class HomeView : Avalonia.Controls.UserControl
{
    /// <summary>Loads the breed/mood picture. The view model keeps the WPF resource path (/Assets/Cat/…).</summary>
    public static IValueConverter CatPicture { get; } = new FuncValueConverter<string, Bitmap?>(path =>
    {
        if (string.IsNullOrEmpty(path))
            return null;
        var uri = new Uri("avares://CatToolBox" + (path.StartsWith('/') ? path : "/" + path));
        return AssetLoader.Exists(uri) ? new Bitmap(AssetLoader.Open(uri)) : null;
    });

    /// <summary>True when the cat's mood is blank (無).</summary>
    public static IValueConverter IsBlank { get; } = new FuncValueConverter<CatMood, bool>(mood => mood == CatMood.Blank);

    /// <summary>True when the cat's mood is sad (哀).</summary>
    public static IValueConverter IsSad { get; } = new FuncValueConverter<CatMood, bool>(mood => mood == CatMood.Sad);

    /// <summary>True when the cat's mood is happy (喜).</summary>
    public static IValueConverter IsHappy { get; } = new FuncValueConverter<CatMood, bool>(mood => mood == CatMood.Happy);

    /// <summary>Initializes a new instance of the <see cref="HomeView"/> class.</summary>
    public HomeView() => InitializeComponent();
}
