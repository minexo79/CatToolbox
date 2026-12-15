using System.Windows;
using System.Windows.Controls;
using FontAwesome.Sharp;
using CatToolBox.App.Messages;

namespace CatToolBox.App.Controls;

/// <summary>
/// One entry of the sidebar: an icon, a label (the content) and the page it opens. The sidebar is a plain ListBox whose
/// SelectedValue is bound to the current page, so no glue code is needed. Look: Controls/AppStyles.xaml.
/// </summary>
public sealed class NavItem : ListBoxItem
{
    public static readonly DependencyProperty IconProperty =
        DependencyProperty.Register(nameof(Icon), typeof(IconChar), typeof(NavItem));
    public static readonly DependencyProperty PageProperty =
        DependencyProperty.Register(nameof(Page), typeof(AppPage), typeof(NavItem));

    public static readonly DependencyProperty IsChildProperty =
        DependencyProperty.Register(nameof(IsChild), typeof(bool), typeof(NavItem));

    /// <summary>A sub-page of the entry above it: a shorter row (the sidebar is only as wide as an icon, so there is no indent).</summary>
    public bool IsChild { get => (bool)GetValue(IsChildProperty); set => SetValue(IsChildProperty, value); }

    public IconChar Icon { get => (IconChar)GetValue(IconProperty); set => SetValue(IconProperty, value); }
    public AppPage Page { get => (AppPage)GetValue(PageProperty); set => SetValue(PageProperty, value); }
}
