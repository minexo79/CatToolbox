using System.Windows;
using CatToolBox.App.Localization;
using CatToolBox.Core.Terminals;
using AdonisMessageBox = AdonisUI.Controls.MessageBox;
using AdonisButtons = AdonisUI.Controls.MessageBoxButton;
using AdonisImage = AdonisUI.Controls.MessageBoxImage;
using AdonisResult = AdonisUI.Controls.MessageBoxResult;

namespace CatToolBox.App.Terminals;

/// <summary>
/// Asks, on the UI thread, whether to trust an SSH host key: one seen for the first time, or a new one on an address that is
/// already trusted under another key (with a warning, and No as the default). Declining (or no window) means no.
/// </summary>
public sealed class MessageBoxHostKeyPrompt : IHostKeyPrompt
{
    public Task<bool> ConfirmAsync(string host, int port, string fingerprint, IReadOnlyList<string> trusted)
    {
        var app = Application.Current;
        if (app is null) return Task.FromResult(false);

        return app.Dispatcher.InvokeAsync(() =>
        {
            var translator = Translator.Instance;
            var changed = trusted.Count > 0;
            var answer = AdonisMessageBox.Show(
                DialogOwner.Current,
                changed
                    ? translator.Get("Terminal.HostKey.ChangedMessage", host, port, fingerprint, string.Join("\n", trusted))
                    : translator.Get("Terminal.HostKey.Message", host, port, fingerprint),
                translator.Get(changed ? "Terminal.HostKey.ChangedTitle" : "Terminal.HostKey.Title"),
                AdonisButtons.YesNo,
                changed ? AdonisImage.Warning : AdonisImage.Question,
                changed ? AdonisResult.No : AdonisResult.Yes);
            return answer == AdonisResult.Yes;
        }).Task;
    }
}
