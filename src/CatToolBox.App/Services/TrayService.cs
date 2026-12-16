using System.Drawing;
using System.Windows;
using System.Windows.Controls;
using Hardcodet.Wpf.TaskbarNotification;
using CatToolBox.App.Localization;
using CatToolBox.App.Startup;

namespace CatToolBox.App.Services;

/// <summary>
/// The system-tray icon and its menu: Open / new serial monitor window / new terminal window / Check posts now / Exit. Double-click opens the window.
/// The icon is the app icon (Assets/app.ico). Menu texts and the tooltip follow the current language.
/// </summary>
public sealed class TrayService : IDisposable
{
    private readonly TaskbarIcon _icon;
    private readonly List<(MenuItem Item, string Key)> _items = [];

    public TrayService(MainWindowController window, AppCommandRunner commands)
    {
        _icon = new TaskbarIcon { Icon = LoadIcon(), ContextMenu = new ContextMenu() };

        foreach (var (command, key, _) in AppMenu.Items)
            AddItem(key, () => commands.Run(command));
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

    private void AddItem(string key, Action onClick)
    {
        var item = new MenuItem();
        item.Click += (_, _) => onClick();
        _icon.ContextMenu!.Items.Add(item);
        _items.Add((item, key));
    }

    private void UpdateTexts()
    {
        foreach (var (item, key) in _items)
            item.Header = Translator.Instance.Get(key);
        _icon.ToolTipText = Translator.Instance.Get("App.Title");
    }

    private void OnLanguageChanged(object? sender, EventArgs e) => UpdateTexts();

    public void Dispose()
    {
        Translator.Instance.LanguageChanged -= OnLanguageChanged;
        _icon.Dispose();
    }
}
