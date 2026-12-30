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
    private readonly List<(MenuItem Item, AppCommand Command, string Key)> _items = [];
    private readonly Func<AppCommand, (string Key, bool Enabled)?>? _dynamic;

    /// <param name="dynamic">Text and state of the entries that change; null for the fixed ones.</param>
    public AppContextMenu(Action<AppCommand> run, Func<AppCommand, (string Key, bool Enabled)?>? dynamic = null)
    {
        _dynamic = dynamic;
        foreach (var (command, key, _) in AppMenu.Items)
        {
            var item = new MenuItem();
            item.Click += (_, _) => run(command);
            Menu.Items.Add(item);
            _items.Add((item, command, key));
        }
        Refresh();
        Translator.Instance.LanguageChanged += OnLanguageChanged;
    }

    public ContextMenu Menu { get; } = new();

    public void Refresh()
    {
        foreach (var (item, command, key) in _items)
        {
            var now = _dynamic?.Invoke(command);
            item.Header = Translator.Instance.Get(now?.Key ?? key);
            item.IsEnabled = now?.Enabled ?? true;
        }
    }

    private void OnLanguageChanged(object? sender, EventArgs e) => Refresh();

    public void Dispose() => Translator.Instance.LanguageChanged -= OnLanguageChanged;
}
