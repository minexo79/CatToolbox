using System.Globalization;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;

namespace CatToolBox.App.Controls;

/// <summary>
/// A whole-number box with up / down arrows (AdonisUI ships none).
///   typing              → nothing happens until Enter or leaving the box, then <see cref="Commit"/>
///   arrows, Up and Down → <see cref="StepBy"/>
/// Out-of-range numbers are moved to the nearest limit; text that is not a number puts the last value back.
/// 整數輸入框：離開或按 Enter 才生效，超出範圍取最近的界限，非數字則還原。
/// </summary>
public partial class NumberBox : UserControl
{
    public static readonly DependencyProperty MinimumProperty =
        DependencyProperty.Register(nameof(Minimum), typeof(int), typeof(NumberBox), new PropertyMetadata(0));
    public static readonly DependencyProperty MaximumProperty =
        DependencyProperty.Register(nameof(Maximum), typeof(int), typeof(NumberBox), new PropertyMetadata(int.MaxValue));
    public static readonly DependencyProperty ValueProperty =
        DependencyProperty.Register(nameof(Value), typeof(int), typeof(NumberBox),
            new FrameworkPropertyMetadata(0, FrameworkPropertyMetadataOptions.BindsTwoWayByDefault, (d, _) => ((NumberBox)d).ShowValue()));

    public NumberBox()
    {
        InitializeComponent();
        ShowValue();
    }

    public int Minimum { get => (int)GetValue(MinimumProperty); set => SetValue(MinimumProperty, value); }
    public int Maximum { get => (int)GetValue(MaximumProperty); set => SetValue(MaximumProperty, value); }
    public int Value { get => (int)GetValue(ValueProperty); set => SetValue(ValueProperty, value); }

    /// <summary>The text box inside (exposed for tests).</summary>
    public TextBox InputControl => Input;

    /// <summary>Takes over the typed text.</summary>
    public void Commit()
    {
        if (long.TryParse(Input.Text, NumberStyles.Integer, CultureInfo.CurrentCulture, out var typed))
            SetClamped(typed);
        ShowValue();   // also when the value did not change: "007" or "abc" must not stay in the box
    }

    /// <summary>Takes over the typed text, then moves the value up or down.</summary>
    public void StepBy(int delta)
    {
        Commit();
        SetClamped((long)Value + delta);
    }

    private void SetClamped(long value) => Value = (int)Math.Clamp(value, Minimum, Maximum);

    private void ShowValue() => Input.Text = Value.ToString(CultureInfo.CurrentCulture);

    private void OnUp(object sender, RoutedEventArgs e) => StepBy(1);

    private void OnDown(object sender, RoutedEventArgs e) => StepBy(-1);

    private void OnInputLostFocus(object sender, KeyboardFocusChangedEventArgs e) => Commit();

    private void OnInputKeyDown(object sender, KeyEventArgs e)
    {
        switch (e.Key)
        {
            case Key.Enter: Commit(); break;
            case Key.Up: StepBy(1); break;
            case Key.Down: StepBy(-1); break;
            default: return;
        }
        e.Handled = true;
    }
}
