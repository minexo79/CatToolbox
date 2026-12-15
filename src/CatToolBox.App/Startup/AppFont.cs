using System.Windows;
using System.Windows.Media;

namespace CatToolBox.App.Startup;

/// <summary>
/// One font for the whole app: Microsoft JhengHei (微軟正黑體). The family is defined here once and reaches every text
/// in three ways:
///   1. the resource "AppFontFamily", set on MainWindow and ToastWindow (their children inherit it);
///   2. ModernWpf's own font resources (<c>ContentControlThemeFontFamily</c> and friends), which its control styles use,
///      are overridden with the same family, so library controls do not fall back to Segoe UI;
///   3. FontAwesome icons and ModernWpf's built-in glyphs (chevrons, the Settings gear) keep their icon fonts on purpose.
/// 全軟體統一使用微軟正黑體；圖示字型保留。
/// </summary>
public static class AppFont
{
    public const string Family = "Microsoft JhengHei UI, Microsoft JhengHei";

    /// <summary>Call once at startup, before any window is created.</summary>
    public static void Apply(Application app)
    {
        var font = new FontFamily(Family);
        app.Resources["AppFontFamily"] = font;
        app.Resources["ContentControlThemeFontFamily"] = font;
    }
}
