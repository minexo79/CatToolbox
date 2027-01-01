using System.Windows;
using System.Windows.Controls;
using FontAwesome.Sharp;

namespace CatToolBox.UI.Controls;

/// <summary>A flat tool bar button: FontAwesome icon plus label. Look: Themes/Controls/Buttons.xaml.</summary>
public sealed class CommandButton : Button
{
    public static readonly DependencyProperty IconProperty =
        DependencyProperty.Register(nameof(Icon), typeof(IconChar), typeof(CommandButton));
    public static readonly DependencyProperty LabelProperty =
        DependencyProperty.Register(nameof(Label), typeof(string), typeof(CommandButton));

    public IconChar Icon { get => (IconChar)GetValue(IconProperty); set => SetValue(IconProperty, value); }
    public string? Label { get => (string?)GetValue(LabelProperty); set => SetValue(LabelProperty, value); }
}
