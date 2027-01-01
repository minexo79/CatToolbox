using System.Windows;
using System.Windows.Controls;

namespace CatToolBox.UI;

/// <summary>
/// Grey hint text inside an empty TextBox or PasswordBox: <c>ui:Watermark.Text="Search"</c>. The box's template shows it
/// while <see cref="IsEmptyProperty"/> is true, which this class keeps up to date.
/// </summary>
public static class Watermark
{
    public static readonly DependencyProperty TextProperty =
        DependencyProperty.RegisterAttached("Text", typeof(string), typeof(Watermark), new PropertyMetadata("", OnTextChanged));
    public static readonly DependencyProperty IsEmptyProperty =
        DependencyProperty.RegisterAttached("IsEmpty", typeof(bool), typeof(Watermark), new PropertyMetadata(false));

    public static string GetText(DependencyObject box) => (string)box.GetValue(TextProperty);
    public static void SetText(DependencyObject box, string value) => box.SetValue(TextProperty, value);
    public static bool GetIsEmpty(DependencyObject box) => (bool)box.GetValue(IsEmptyProperty);
    public static void SetIsEmpty(DependencyObject box, bool value) => box.SetValue(IsEmptyProperty, value);

    private static void OnTextChanged(DependencyObject d, DependencyPropertyChangedEventArgs e)
    {
        switch (d)
        {
            case TextBox text:
                text.TextChanged -= OnChanged;
                text.TextChanged += OnChanged;
                Update(text);
                break;
            case PasswordBox password:
                password.PasswordChanged -= OnChanged;
                password.PasswordChanged += OnChanged;
                Update(password);
                break;
        }
    }

    private static void OnChanged(object sender, RoutedEventArgs e) => Update((Control)sender);

    private static void Update(Control box) =>
        SetIsEmpty(box, box is TextBox t ? t.Text.Length == 0 : box is PasswordBox p && p.SecurePassword.Length == 0);
}
