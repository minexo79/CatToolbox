using System.Windows.Media;
using CatToolBox.App.Localization;
using CatToolBox.UI.Theming;
using CommunityToolkit.Mvvm.ComponentModel;

namespace CatToolBox.App.ViewModels;

/// <summary>One round swatch of the accent colour picker.</summary>
public sealed partial class AccentSwatch : ObservableObject
{
    [ObservableProperty] private bool _isSelected;

    public AccentSwatch(AccentColor color)
    {
        Key = color.Key;
        Fill = new SolidColorBrush((Color)ColorConverter.ConvertFromString(color.Hex));
        Fill.Freeze();
        Translator.Instance.PropertyChanged += (_, _) => OnPropertyChanged(nameof(Name));
    }

    public string Key { get; }
    public SolidColorBrush Fill { get; }
    public string Name => Translator.Instance.Get($"Accent.{Key}");
}
