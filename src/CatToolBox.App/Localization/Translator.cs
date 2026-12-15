using System.ComponentModel;
using System.Globalization;
using System.Windows;
using CatToolBox.Core.Abstractions;

namespace CatToolBox.App.Localization;

/// <summary>
/// The one place that turns a string key into text in the current language.
///
/// How it works:
///   1. The texts live in WPF's built-in XAML resource dictionaries: Localization/Strings.zh-TW.xaml and
///      Localization/Strings.en.xaml (one &lt;sys:String x:Key="..."&gt; per text).
///   2. <see cref="SetLanguage"/> loads the chosen dictionary (and English as a fallback) and raises
///      "Item[]" so every XAML binding made with <c>{l:Tr Key}</c> refreshes at once, with no restart.
///   3. Code that needs a text (errors, status lines, tray menu) calls <see cref="Get"/>.
///   A key that is missing in both dictionaries is shown as the key itself, so a gap is visible instead of blank.
///
/// Flowchart of <see cref="Get"/>:
///
///   Get(key, args)
///     |
///     v
///   in current language? -- yes --> format args, return
///     | no
///     v
///   in English fallback? -- yes --> format args, return
///     | no
///     v
///   return the key itself (visible gap)
///
/// This is deliberately a process-wide singleton, like WPF's own resource system: static option lists and
/// markup extensions have no other way to reach it.
/// 字串來源：WPF 內建 XAML ResourceDictionary；切換語言時通知所有 {l:Tr} 綁定即時更新。
/// </summary>
public sealed class Translator : INotifyPropertyChanged
{
    private static readonly IReadOnlyDictionary<string, string> Empty = new Dictionary<string, string>();

    private Func<string, IReadOnlyDictionary<string, string>> _loader = XamlDictionaryLoader.Load;
    private IReadOnlyDictionary<string, string> _current = Empty;
    private IReadOnlyDictionary<string, string> _fallback = Empty;

    public static Translator Instance { get; } = new();

    /// <summary>The loaded language code ("zh-TW" / "en"); empty before <see cref="SetLanguage"/>.</summary>
    public string Language { get; private set; } = "";

    public event PropertyChangedEventHandler? PropertyChanged;

    /// <summary>Raised after the language changed (view models that cache texts rebuild them).</summary>
    public event EventHandler? LanguageChanged;

    /// <summary>XAML indexer used by <c>{l:Tr Key}</c>.</summary>
    public string this[string key] => Get(key);

    /// <summary>Replaces how dictionaries are loaded and clears what was loaded (null = the real XAML files). Tests use this; the app never does.</summary>
    public void UseLoader(Func<string, IReadOnlyDictionary<string, string>>? loader)
    {
        _loader = loader ?? XamlDictionaryLoader.Load;
        _current = Empty;       // back to a pristine "nothing loaded" state
        _fallback = Empty;
        Language = "";
    }

    public void SetLanguage(string language)
    {
        _current = _loader(language);
        _fallback = language == AppLanguages.English ? _current : _loader(AppLanguages.English);
        Language = language;

        PropertyChanged?.Invoke(this, new PropertyChangedEventArgs("Item[]"));
        PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(Language)));
        LanguageChanged?.Invoke(this, EventArgs.Empty);
    }

    public bool TryGet(string key, out string text)
    {
        if (_current.TryGetValue(key, out var found) || _fallback.TryGetValue(key, out found))
        {
            text = found;
            return true;
        }

        text = key;
        return false;
    }

    /// <summary>The text for <paramref name="key"/> with <c>{0}</c>, <c>{1}</c>… replaced by <paramref name="args"/>.</summary>
    public string Get(string key, params object[] args)
    {
        if (!TryGet(key, out var text))
            return args.Length == 0 ? key : $"{key} {string.Join(' ', args)}"; // visible gap, keeps the data
        return Format(text, args);
    }

    /// <summary>Like <see cref="Get"/> but uses <paramref name="fallback"/> (not the key) when there is no translation.</summary>
    public string GetOrDefault(string key, string fallback, params object[] args) =>
        TryGet(key, out var text) ? Format(text, args) : fallback;

    private static string Format(string text, object[] args)
    {
        if (args.Length == 0)
            return text;
        try { return string.Format(CultureInfo.CurrentCulture, text, args); }
        catch (FormatException) { return text; }
    }
}

/// <summary>Reads Strings.&lt;code&gt;.xaml (a WPF ResourceDictionary of strings) from the app's resources.</summary>
internal static class XamlDictionaryLoader
{
    public static IReadOnlyDictionary<string, string> Load(string language)
    {
        var dictionary = new ResourceDictionary
        {
            Source = new Uri($"/CatToolBox.App;component/Localization/Strings.{language}.xaml", UriKind.Relative),
        };
        return dictionary.Keys.Cast<object>()
            .Where(k => k is string && dictionary[k] is string)
            .ToDictionary(k => (string)k, k => (string)dictionary[k]);
    }
}
