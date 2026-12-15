using System.Windows;
using ModernWpf.Controls;
using CatToolBox.App.Localization;

namespace CatToolBox.App.Views;

/// <summary>
/// A small modal popup with a name box (and, for categories, a colour field). The caller hands in what to do on Save;
/// if that returns an error text (e.g. a duplicate name) the popup stays open and shows it.
/// </summary>
public partial class ItemEditDialog : ContentDialog
{
    private Func<string, string?, Task<string?>>? _submit;

    public ItemEditDialog(string title, string name, string? colorHex)
    {
        InitializeComponent();
        Title = title;
        PrimaryButtonText = Translator.Instance.Get("Common.Save");
        CloseButtonText = Translator.Instance.Get("Common.Cancel");
        NameBox.Text = name;
        ColorPanel.Visibility = colorHex is null ? Visibility.Collapsed : Visibility.Visible;
        if (colorHex is not null)
            ColorBox.Hex = colorHex;

        Loaded += (_, _) => { NameBox.Focus(); NameBox.SelectAll(); };
        Closing += OnClosing;
    }

    /// <summary>Shows the popup. <paramref name="submit"/> gets (name, colour or null) and returns an error text, or null when it worked.</summary>
    public async Task<bool> ShowAsync(Func<string, string?, Task<string?>> submit)
    {
        _submit = submit;
        return await ShowAsync() == ContentDialogResult.Primary;
    }

    private async void OnClosing(ContentDialog sender, ContentDialogClosingEventArgs args)
    {
        if (args.Result != ContentDialogResult.Primary || _submit is null)
            return;

        var deferral = args.GetDeferral();
        try
        {
            var error = await _submit(NameBox.Text, ColorPanel.Visibility == Visibility.Visible ? ColorBox.Hex : null);
            if (error is not null)
            {
                ErrorBlock.Text = error;
                ErrorBlock.Visibility = Visibility.Visible;
                args.Cancel = true;
            }
        }
        finally
        {
            deferral.Complete();
        }
    }
}
