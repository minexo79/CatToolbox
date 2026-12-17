using Avalonia;
using Avalonia.Controls;

namespace CatToolBox.Mac.Controls;

/// <summary>One row of the Settings page: a title, an optional description and the setting's control on the right. Look: Styles/AppStyles.axaml.</summary>
public sealed class SettingCard : ContentControl
{
    public static readonly StyledProperty<string?> TitleProperty = AvaloniaProperty.Register<SettingCard, string?>(nameof(Title));
    public static readonly StyledProperty<string?> DescriptionProperty = AvaloniaProperty.Register<SettingCard, string?>(nameof(Description));

    public string? Title { get => GetValue(TitleProperty); set => SetValue(TitleProperty, value); }
    public string? Description { get => GetValue(DescriptionProperty); set => SetValue(DescriptionProperty, value); }
}
