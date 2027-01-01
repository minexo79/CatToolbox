using System.Windows;
using System.Windows.Media;
using Microsoft.Win32;

namespace CatToolBox.UI.Theming;

/// <summary>
/// Holds the colours of the running app. A theme is one dictionary of <c>Ui.Brush.*</c> brushes; changing theme or accent
/// swaps that dictionary, and every <c>DynamicResource</c> follows at once.
/// </summary>
public static class ThemeManager
{
    private static ResourceDictionary? _palette;

    public static UiTheme Current { get; private set; } = UiTheme.Dark;
    public static string AccentKey { get; private set; } = AccentPalette.DefaultKey;

    public static event EventHandler? Changed;

    public static void Apply(Application app, UiTheme theme, string? accentKey)
    {
        var palette = BuildPalette(theme, accentKey);
        var merged = app.Resources.MergedDictionaries;
        var at = _palette is null ? -1 : merged.IndexOf(_palette);
        if (at >= 0)
            merged[at] = palette;
        else
            merged.Insert(0, palette);
        _palette = palette;
        Current = theme;
        AccentKey = AccentPalette.Find(accentKey).Key;
        Changed?.Invoke(null, EventArgs.Empty);
    }

    /// <summary>What Windows is set to for apps; light when it cannot be read.</summary>
    public static UiTheme SystemTheme() =>
        Registry.GetValue(@"HKEY_CURRENT_USER\Software\Microsoft\Windows\CurrentVersion\Themes\Personalize", "AppsUseLightTheme", 1) is 0
            ? UiTheme.Dark : UiTheme.Light;

    public static ResourceDictionary BuildPalette(UiTheme theme, string? accentKey)
    {
        var dark = theme == UiTheme.Dark;
        var palette = new ResourceDictionary();

        Color Add(string key, string light, string darkHex)
        {
            var color = Parse(dark ? darkHex : light);
            Put(key, color);
            return color;
        }

        void Put(string key, Color color)
        {
            var brush = new SolidColorBrush(color);
            brush.Freeze();
            palette["Ui.Brush." + key] = brush;
        }

        var background = Add("Background", "#F5F7FA", "#1A1D21");
        var surface = Add("Surface", "#FFFFFF", "#23272C");
        Add("SurfaceAlt", "#EEF1F4", "#2E3338");
        Add("Sidebar", "#FFFFFF", "#15171A");
        Add("DataSurface", "#FFFFFF", "#1E2126");
        Add("Border", "#DEE2E6", "#3A4046");
        Add("Text", "#212529", "#E4E7EA");
        Add("TextMuted", "#5F6871", "#ADB5BD");
        Add("Success", "#198754", "#3FB27F");
        Add("Warning", "#A96800", "#FFC107");
        Add("Danger", "#C92A37", "#F0707B");
        Add("Terminal", "#1B1B21", "#1B1B21");
        Add("TerminalText", "#D4D4D4", "#D4D4D4");

        var accent = Parse(AccentPalette.Find(accentKey).Hex);
        accent = ColorContrast.EnsureContrast(accent, background);
        accent = ColorContrast.EnsureContrast(accent, surface);
        Put("Accent", accent);
        Put("AccentHover", Mix(accent, dark ? Colors.White : Colors.Black, 0.15));
        Put("AccentSubtle", Mix(surface, accent, dark ? 0.25 : 0.12));
        Put("OnAccent", ColorContrast.TextOn(accent));

        // The sidebar is a solid bar of the chosen colour itself, the same in both themes.
        var nav = Parse(AccentPalette.Find(accentKey).Hex);
        // Icons stay white unless the colour is too pale for them to be seen.
        Put("Nav", nav);
        Put("NavText", ColorContrast.Ratio(nav, Colors.White) >= 2.0 ? Colors.White : Parse("#212529"));
        // A very dark colour cannot be told apart once darkened, so those are lightened instead.
        var shade = ColorContrast.Ratio(nav, Colors.Black) < 2.5 ? Colors.White : Colors.Black;
        Put("NavHover", Mix(nav, shade, 0.12));
        Put("NavSelected", Mix(nav, shade, 0.25));
        return palette;
    }

    private static Color Parse(string hex) => (Color)ColorConverter.ConvertFromString(hex);

    private static Color Mix(Color from, Color to, double amount)
    {
        byte Channel(byte a, byte b) => (byte)Math.Round(a + (b - a) * amount);
        return Color.FromRgb(Channel(from.R, to.R), Channel(from.G, to.G), Channel(from.B, to.B));
    }
}
