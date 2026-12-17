using Avalonia.Data;
using Avalonia.Markup.Xaml;
using CatToolBox.App.Localization;

namespace CatToolBox.Mac.Localization;

/// <summary>
/// AXAML text lookup, as in the WPF shell: <c>Text="{l:Tr Nav.Todos}"</c>. A one-way binding to the shared
/// <see cref="Translator"/>'s indexer, so the text re-reads itself when the language changes (no restart).
/// </summary>
public sealed class TrExtension(string key) : MarkupExtension
{
    public string Key { get; set; } = key;

    public override object ProvideValue(IServiceProvider serviceProvider) =>
        new Binding($"[{Key}]") { Source = Translator.Instance, Mode = BindingMode.OneWay };
}
