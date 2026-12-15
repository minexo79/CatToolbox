using System.Windows.Markup;
using FontAwesome.Sharp;
using ModernWpf.Controls;

namespace CatToolBox.App.Controls;

/// <summary>
/// XAML: <c>Icon="{c:FaIcon ListCheck}"</c>. ModernWpf's navigation items, buttons and command bar only accept its own
/// <see cref="IconElement"/> types, not FontAwesome's <c>IconBlock</c>; this gives them a <see cref="FontIcon"/> that draws the
/// FontAwesome glyph, so the app keeps FontAwesome icons everywhere while using the library's built-in controls.
/// </summary>
[MarkupExtensionReturnType(typeof(FontIcon))]
public sealed class FaIconExtension(IconChar icon) : MarkupExtension
{
    [ConstructorArgument("icon")]
    public IconChar Icon { get; set; } = icon;

    public double Size { get; set; } = 16;

    public override object ProvideValue(IServiceProvider serviceProvider)
    {
        // An IconBlock already knows which FontAwesome font file and style the glyph lives in.
        var source = new IconBlock { Icon = Icon };
        return new FontIcon
        {
            FontFamily = source.FontFamily,
            Glyph = char.ConvertFromUtf32((int)Icon),
            FontSize = Size,
        };
    }
}
