using System.Drawing;
using System.Windows;
using Hardcodet.Wpf.TaskbarNotification;
using CatToolBox.App.Localization;

namespace CatToolBox.App.Services;

/// <summary>
/// The system-tray icon and its menu (<see cref="AppContextMenu"/>). Double-click opens the window.
/// The icon is the app icon (Assets/app.ico). The tooltip follows the current language.
/// </summary>
public sealed class TrayService : IDisposable
{
    private readonly TaskbarIcon _icon;
    private readonly AppContextMenu _menu;

    public TrayService(MainWindowController window, AppCommandRunner commands)
    {
        _menu = new AppContextMenu(commands.Run);
        _icon = new TaskbarIcon { Icon = LoadIcon(), ContextMenu = _menu.Menu };
        UpdateTexts();

        _icon.TrayMouseDoubleClick += (_, _) => window.ShowMain();
        Translator.Instance.LanguageChanged += OnLanguageChanged;
    }

    private static Icon LoadIcon()
    {
        var resource = Application.GetResourceStream(new Uri("pack://application:,,,/Assets/app.ico"))
            ?? throw new InvalidOperationException("Assets/app.ico is missing from the app resources.");
        using var stream = resource.Stream;
        return new Icon(stream);
    }

    private void UpdateTexts() => _icon.ToolTipText = Translator.Instance.Get("App.Title");

    private void OnLanguageChanged(object? sender, EventArgs e) => UpdateTexts();

    public void Dispose()
    {
        Translator.Instance.LanguageChanged -= OnLanguageChanged;
        _menu.Dispose();
        _icon.Dispose();
    }
}
