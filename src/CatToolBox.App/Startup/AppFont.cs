using System.Windows;
using System.Windows.Media;
using CatToolBox.Core.Abstractions;

namespace CatToolBox.App.Startup;

/// <summary>
/// One font for the whole app: Microsoft JhengHei (微軟正黑體), or Microsoft YaHei (微软雅黑) in Simplified Chinese.
/// The family is defined here once and reaches every text in two ways:
///   1. the resource "AppFontFamily", set on the windows (their children inherit it);
///   2. the app-wide TextBlock style in App.xaml, for text outside those windows (menus, tool tips).
/// FontAwesome icons and the window buttons keep their icon fonts on purpose.
/// 全軟體統一使用微軟正黑體；圖示字型保留。
/// </summary>
public static class AppFont
{
    public const string Family = "Microsoft JhengHei UI, Microsoft JhengHei";

    public const string SimplifiedFamily = "Microsoft YaHei UI, Microsoft YaHei";

    public static string FamilyFor(string language) =>
        language == AppLanguages.SimplifiedChinese ? SimplifiedFamily : Family;

    /// <summary>At startup, and again when the language changes (windows follow through DynamicResource).</summary>
    public static void Apply(Application app, string language) =>
        app.Resources["AppFontFamily"] = new FontFamily(FamilyFor(language));
}
