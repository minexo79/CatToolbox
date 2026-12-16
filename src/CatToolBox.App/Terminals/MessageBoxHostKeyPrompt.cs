using System.Windows;
using CatToolBox.App.Localization;
using CatToolBox.Core.Terminals;
using AdonisMessageBox = AdonisUI.Controls.MessageBox;
using AdonisButtons = AdonisUI.Controls.MessageBoxButton;
using AdonisImage = AdonisUI.Controls.MessageBoxImage;
using AdonisResult = AdonisUI.Controls.MessageBoxResult;

namespace CatToolBox.App.Terminals;

/// <summary>Asks, on the UI thread, whether to trust an SSH host seen for the first time. Declining (or no window) means no.</summary>
public sealed class MessageBoxHostKeyPrompt : IHostKeyPrompt
{
    public Task<bool> ConfirmAsync(string host, int port, string fingerprint)
    {
        var app = Application.Current;
        if (app is null) return Task.FromResult(false);

        return app.Dispatcher.InvokeAsync(() =>
        {
            var translator = Translator.Instance;
            var answer = AdonisMessageBox.Show(
                DialogOwner.Current,
                translator.Get("Terminal.HostKey.Message", host, port, fingerprint),
                translator.Get("Terminal.HostKey.Title"),
                AdonisButtons.YesNo,
                AdonisImage.Question);
            return answer == AdonisResult.Yes;
        }).Task;
    }
}
