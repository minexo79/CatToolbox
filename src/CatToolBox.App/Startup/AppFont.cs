using System.Windows;
using System.Windows.Media;

namespace CatToolBox.App.Startup;

/// <summary>
/// One font for the whole app: Microsoft JhengHei (微軟正黑體). The family is defined here once and reaches every text
/// in two ways:
///   1. the resource "AppFontFamily", set on the windows (their children inherit it);
///   2. the app-wide TextBlock style in App.xaml, for text outside those windows (menus, tool tips).
/// FontAwesome icons and AdonisUI's window buttons keep their icon fonts on purpose.
/// 全軟體統一使用微軟正黑體；圖示字型保留。
/// </summary>
public static class AppFont
{
    public const string Family = "Microsoft JhengHei UI, Microsoft JhengHei";

    /// <summary>Call once at startup, before any window is created.</summary>
    public static void Apply(Application app)
    {
        app.Resources["AppFontFamily"] = new FontFamily(Family);
    }
}
