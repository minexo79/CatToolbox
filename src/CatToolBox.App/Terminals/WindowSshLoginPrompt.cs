using System.Windows;
using CatToolBox.App.Views.Terminals;

namespace CatToolBox.App.Terminals;

/// <summary>Shows the password popup on the UI thread. No window (app closing) counts as cancelled.</summary>
public sealed class WindowSshLoginPrompt : ISshLoginPrompt
{
    public Task<string?> AskAsync(string host, int port, string user, bool passphrase)
    {
        var app = Application.Current;
        if (app is null) return Task.FromResult<string?>(null);

        return app.Dispatcher.InvokeAsync(() =>
        {
            var dialog = new SshLoginDialog(host, port, user, passphrase);
            return dialog.ShowDialog() == true ? dialog.Secret : null;
        }).Task;
    }
}
