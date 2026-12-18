using System.Windows;
using CatToolBox.App.Localization;
using CatToolBox.App.Terminals;
using Microsoft.Win32;
using AdonisMessageBox = AdonisUI.Controls.MessageBox;
using AdonisButtons = AdonisUI.Controls.MessageBoxButton;
using AdonisImage = AdonisUI.Controls.MessageBoxImage;
using AdonisResult = AdonisUI.Controls.MessageBoxResult;

namespace CatToolBox.App.Services;

/// <summary>
/// The real dialogs of the firmware update tab. The confirmation is a warning with No as the default: installing a system image
/// can leave the device unusable if the power is cut. No window (the app is closing) counts as No.
/// </summary>
public sealed class WpfSwUpdateDialogs : ISwUpdateDialogs
{
    public string? PickFile()
    {
        var dialog = new OpenFileDialog
        {
            Title = Translator.Instance.Get("SwUpdate.Pick.Title"),
            Filter = Translator.Instance.Get("SwUpdate.Pick.Filter") + "|*.swu",
            CheckFileExists = true,
        };
        return dialog.ShowDialog(DialogOwner.Current) == true ? dialog.FileName : null;
    }

    public Task<bool> ConfirmAsync(string host, string fileName, long bytes)
    {
        var app = Application.Current;
        if (app is null)
            return Task.FromResult(false);
        return app.Dispatcher.InvokeAsync(() =>
        {
            var translator = Translator.Instance;
            var answer = AdonisMessageBox.Show(
                DialogOwner.Current,
                translator.Get("SwUpdate.Confirm.Message", fileName, bytes / 1048576.0, host),
                translator.Get("SwUpdate.Confirm.Title"),
                AdonisButtons.YesNo,
                AdonisImage.Warning,
                AdonisResult.No);
            return answer == AdonisResult.Yes;
        }).Task;
    }
}
