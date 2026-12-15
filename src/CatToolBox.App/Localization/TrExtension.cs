using System.Windows.Data;
using System.Windows.Markup;

namespace CatToolBox.App.Localization;

/// <summary>
/// XAML text lookup: <c>Text="{l:Tr Nav.Todos}"</c>. It is a one-way binding to <see cref="Translator"/>'s indexer, so the
/// text re-reads itself when the language changes. 以 {l:Tr Key} 取字串，切換語言時即時更新。
/// </summary>
[MarkupExtensionReturnType(typeof(string))]
public sealed class TrExtension(string key) : MarkupExtension
{
    [ConstructorArgument("key")]
    public string Key { get; set; } = key;

    public override object ProvideValue(IServiceProvider serviceProvider) =>
        new Binding($"[{Key}]") { Source = Translator.Instance, Mode = BindingMode.OneWay }.ProvideValue(serviceProvider);
}
