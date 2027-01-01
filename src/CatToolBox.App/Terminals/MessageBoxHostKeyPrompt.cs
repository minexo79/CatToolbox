using System.Windows;
using CatToolBox.App.Localization;
using CatToolBox.Core.Terminals;
using CatToolBox.UI.Windows;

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
            return UiMessageBox.Confirm(
                DialogOwner.Current,
                translator.Get(changed ? "Terminal.HostKey.ChangedTitle" : "Terminal.HostKey.Title"),
                changed
                    ? translator.Get("Terminal.HostKey.ChangedMessage", host, port, fingerprint, string.Join("\n", trusted))
                    : translator.Get("Terminal.HostKey.Message", host, port, fingerprint),
                translator.Get("Common.Yes"), translator.Get("Common.No"),
                changed ? UiMessageKind.Warning : UiMessageKind.Question, defaultYes: !changed);
        }).Task;
    }
}
