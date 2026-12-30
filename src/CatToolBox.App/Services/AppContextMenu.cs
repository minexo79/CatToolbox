using System.Windows.Controls;
using CatToolBox.App.Localization;
using CatToolBox.App.Startup;

namespace CatToolBox.App.Services;

/// <summary>
/// The menu built from <see cref="AppMenu"/>, shared by the tray icon and the floating button (each has its own instance).
/// Texts follow the current language until it is disposed.
/// </summary>
public sealed class AppContextMenu : IDisposable
{
    private readonly List<(MenuItem Item, string Key)> _items = [];

    public AppContextMenu(Action<AppCommand> run)
    {
        foreach (var (command, key, _) in AppMenu.Items)
        {
            var item = new MenuItem();
            item.Click += (_, _) => run(command);
            Menu.Items.Add(item);
            _items.Add((item, key));
        }
        UpdateTexts();
        Translator.Instance.LanguageChanged += OnLanguageChanged;
    }

    public ContextMenu Menu { get; } = new();

    private void UpdateTexts()
    {
        foreach (var (item, key) in _items)
            item.Header = Translator.Instance.Get(key);
    }

    private void OnLanguageChanged(object? sender, EventArgs e) => UpdateTexts();

    public void Dispose() => Translator.Instance.LanguageChanged -= OnLanguageChanged;
}
