using Avalonia;
using Avalonia.Controls;
using Avalonia.Data;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Media;
using CatToolBox.App.Localization;

namespace CatToolBox.Mac.Views;

/// <summary>Edits a catalog name and, for categories, an RGB colour picked on a hue/saturation wheel.</summary>
public partial class ItemEditDialog : Window
{
    private Func<string, string?, Task<string?>> _submit = null!;
    private double _hue, _saturation;
    private bool _updatingColor;

    /// <summary>Initializes a new instance of the <see cref="ItemEditDialog"/> class.</summary>
    public ItemEditDialog()
    {
        InitializeComponent();
        Opened += (_, _) => { NameBox.Focus(); NameBox.SelectAll(); };
        HexBox.PropertyChanged += (_, e) =>
        {
            if (e.Property == TextBox.TextProperty && !_updatingColor)
                ReadHex();
        };
        Brightness.ValueChanged += (_, _) =>
        {
            if (!_updatingColor)
                CommitColor();
        };
    }

    /// <summary>Shows the modal form. A failed submit returns a translated validation message and keeps the form open.</summary>
    internal Task ShowAsync(Window owner, string titleKey, string name, string? color, Func<string, string?, Task<string?>> submit)
    {
        _submit = submit;
        Bind(TitleProperty, new Binding($"[{titleKey}]") { Source = Translator.Instance });
        NameBox.Text = name;
        ColorPanel.IsVisible = color is not null;
        HexBox.Text = color;
        return ShowDialog(owner);
    }

    private async void OnSave(object? sender, RoutedEventArgs e)
    {
        string? error;
        Form.IsEnabled = false;
        try
        {
            error = await _submit(NameBox.Text ?? "", ColorPanel.IsVisible ? HexBox.Text ?? "" : null);
        }
        finally
        {
            Form.IsEnabled = true;
        }
        if (error is null)
        {
            Close();
            return;
        }
        ErrorBlock.Text = error;
        ErrorBlock.IsVisible = true;
    }

    private void OnCancel(object? sender, RoutedEventArgs e) => Close();

    /// <inheritdoc/>
    protected override void OnClosing(WindowClosingEventArgs e)
    {
        // Don't dismiss the dialog while its command is still updating the catalog.
        if (!Form.IsEnabled)
            e.Cancel = true;
        base.OnClosing(e);
    }

    private void OnPress(object? sender, PointerPressedEventArgs e)
    {
        if (e.GetCurrentPoint(Wheel).Properties.IsLeftButtonPressed)
        {
            e.Pointer.Capture(Wheel);
            Pick(e.GetPosition(Wheel));
        }
    }

    private void OnMove(object? sender, PointerEventArgs e)
    {
        if (e.Pointer.Captured == Wheel)
            Pick(e.GetPosition(Wheel));
    }

    private void OnRelease(object? sender, PointerReleasedEventArgs e) => e.Pointer.Capture(null);

    private void Pick(Point point)
    {
        var radius = Wheel.Width / 2;
        var x = point.X - radius;
        var y = radius - point.Y;
        _hue = (Math.Atan2(y, x) * 180 / Math.PI + 360) % 360;
        _saturation = Math.Min(1, Math.Sqrt(x * x + y * y) / radius);
        CommitColor();
    }

    private void ReadHex()
    {
        // Leave incomplete input alone; the shared service validates on Save. Keep the last meaningful
        // hue for grey and saturation for black, so turning brightness back up restores the colour.
        if (HexBox.Text is not { Length: 7 } text || text[0] != '#' || !Color.TryParse(text, out var color))
            return;
        var hsv = color.ToHsv();
        if (hsv.S > 0) _hue = hsv.H;
        if (hsv.V > 0) _saturation = hsv.S;
        _updatingColor = true;
        Brightness.Value = hsv.V;
        _updatingColor = false;
        ShowColor(color);
    }

    private void CommitColor()
    {
        var color = HsvColor.ToRgb(_hue, _saturation, Brightness.Value, 1);
        _updatingColor = true;
        HexBox.Text = $"#{color.R:X2}{color.G:X2}{color.B:X2}";
        _updatingColor = false;
        ShowColor(color);
    }

    private void ShowColor(Color color)
    {
        var angle = _hue * Math.PI / 180;
        var radius = Wheel.Width / 2;
        var distance = radius * _saturation;
        Thumb.Margin = new Thickness(radius + Math.Cos(angle) * distance - Thumb.Width / 2,
            radius - Math.Sin(angle) * distance - Thumb.Height / 2, 0, 0);
        Swatch.Fill = Thumb.Fill = new SolidColorBrush(color);
        Dimmer.Opacity = 1 - Brightness.Value;
    }
}
