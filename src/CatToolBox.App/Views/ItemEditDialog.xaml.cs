using System.ComponentModel;
using System.Windows;
using AdonisUI.Controls;

namespace CatToolBox.App.Views;

/// <summary>
/// A small modal popup with a name box (and, for categories, a colour field). The caller hands in what to do on Save;
/// if that returns an error text (e.g. a duplicate name) the popup stays open and shows it.
///
///   Save → buttons off → submit → error? -- yes --> show it, buttons on again
///                                   | no
///                                   v
///                                 close
/// The popup cannot be closed while submit is running.
/// </summary>
public partial class ItemEditDialog : AdonisWindow
{
    private Func<string, string?, Task<string?>>? _submit;
    private bool _submitting;

    public ItemEditDialog(string title, string name, string? colorHex)
    {
        InitializeComponent();
        Owner = Application.Current.MainWindow;
        Title = title;
        NameBox.Text = name;
        ColorPanel.Visibility = colorHex is null ? Visibility.Collapsed : Visibility.Visible;
        if (colorHex is not null)
            ColorBox.Hex = colorHex;

        Loaded += (_, _) => { NameBox.Focus(); NameBox.SelectAll(); };
    }

    /// <summary>Shows the popup and waits for it. <paramref name="submit"/> gets (name, colour or null) and returns an error text, or null when it worked.</summary>
    /// <returns>True when the item was saved.</returns>
    public bool ShowModal(Func<string, string?, Task<string?>> submit)
    {
        _submit = submit;
        return ShowDialog() == true;
    }

    private async void OnSave(object sender, RoutedEventArgs e)
    {
        if (_submit is null)
            return;

        string? error;
        _submitting = true;
        Buttons.IsEnabled = false;
        try
        {
            error = await _submit(NameBox.Text, ColorPanel.Visibility == Visibility.Visible ? ColorBox.Hex : null);
        }
        finally
        {
            _submitting = false;
            Buttons.IsEnabled = true;
        }

        if (error is null)
        {
            DialogResult = true;   // closes the window
            return;
        }
        ErrorBlock.Text = error;
        ErrorBlock.Visibility = Visibility.Visible;
    }

    protected override void OnClosing(CancelEventArgs e)
    {
        e.Cancel = _submitting;
        base.OnClosing(e);
    }
}
