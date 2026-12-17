using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.ApplicationLifetimes;
using Avalonia.Input;
using Avalonia.Layout;
using Avalonia.Threading;
using CatToolBox.App.Localization;
using CatToolBox.App.Terminals;
using CatToolBox.Core.Terminals;

namespace CatToolBox.Mac.Platform;

/// <summary>
/// Asks whether to trust an SSH host key: one seen for the first time, or a new one on an address already trusted under
/// another key (a warning; No is the default button). Same texts and rules as the WPF shell. No window means no.
/// </summary>
public sealed class MacHostKeyPrompt : IHostKeyPrompt
{
    public Task<bool> ConfirmAsync(string host, int port, string fingerprint, IReadOnlyList<string> trusted) =>
        Dispatcher.UIThread.InvokeAsync(async () =>
        {
            var t = Translator.Instance;
            var changed = trusted.Count > 0;
            var message = changed
                ? t.Get("Terminal.HostKey.ChangedMessage", host, port, fingerprint, string.Join("\n", trusted))
                : t.Get("Terminal.HostKey.Message", host, port, fingerprint);
            return await Dialogs.AskYesNoAsync(t.Get(changed ? "Terminal.HostKey.ChangedTitle" : "Terminal.HostKey.Title"), message, yesIsDefault: !changed);
        });
}

/// <summary>Asks for the SSH password (or key passphrase) of one connection; used once, never stored. Cancel or no window is null.</summary>
public sealed class MacSshLoginPrompt : ISshLoginPrompt
{
    public Task<string?> AskAsync(string host, int port, string user, bool passphrase) =>
        Dispatcher.UIThread.InvokeAsync(() =>
        {
            var t = Translator.Instance;
            return Dialogs.AskSecretAsync(t.Get("Terminal.Login.Title"),
                t.Get(passphrase ? "Terminal.Login.Passphrase" : "Terminal.Login.Password", user, host, port), t.Get("Terminal.Button.Connect"));
        });
}

/// <summary>Small modal dialogs on the window the user is working in (Avalonia has no message box).</summary>
internal static class Dialogs
{
    private static Window? Owner =>
        Application.Current?.ApplicationLifetime is IClassicDesktopStyleApplicationLifetime desktop
            ? desktop.Windows.FirstOrDefault(w => w.IsActive) ?? desktop.MainWindow
            : null;

    public static async Task<bool> AskYesNoAsync(string title, string message, bool yesIsDefault)
    {
        if (Owner is not { } owner)
            return false;
        var t = Translator.Instance;
        var answer = false;
        var dialog = NewDialog(title);
        var yes = new Button { Content = t.Get("Common.Yes"), IsDefault = yesIsDefault, MinWidth = 90 };
        var no = new Button { Content = t.Get("Common.No"), IsDefault = !yesIsDefault, IsCancel = true, MinWidth = 90 };
        yes.Click += (_, _) => { answer = true; dialog.Close(); };
        no.Click += (_, _) => dialog.Close();
        dialog.Content = Layout(new SelectableTextBlock { Text = message, TextWrapping = Avalonia.Media.TextWrapping.Wrap, MaxWidth = 460 }, yes, no);
        await dialog.ShowDialog(owner);
        return answer;
    }

    public static async Task<string?> AskSecretAsync(string title, string prompt, string confirm)
    {
        if (Owner is not { } owner)
            return null;
        string? secret = null;
        var dialog = NewDialog(title);
        var box = new TextBox { PasswordChar = '•', Width = 340 };
        var ok = new Button { Content = confirm, IsDefault = true, MinWidth = 90 };
        var cancel = new Button { Content = Translator.Instance.Get("Common.Cancel"), IsCancel = true, MinWidth = 90 };
        ok.Click += (_, _) => { secret = box.Text ?? ""; dialog.Close(); };
        cancel.Click += (_, _) => dialog.Close();
        dialog.Content = Layout(new StackPanel { Spacing = 8, Children = { new TextBlock { Text = prompt, TextWrapping = Avalonia.Media.TextWrapping.Wrap, MaxWidth = 340 }, box } }, ok, cancel);
        dialog.Opened += (_, _) => box.Focus(NavigationMethod.Tab);
        await dialog.ShowDialog(owner);
        return secret;
    }

    private static Window NewDialog(string title) => new()
    {
        Title = title,
        SizeToContent = SizeToContent.WidthAndHeight,
        CanResize = false,
        ShowInTaskbar = false,
        WindowStartupLocation = WindowStartupLocation.CenterOwner,
    };

    private static Control Layout(Control body, Button first, Button second) => new StackPanel
    {
        Margin = new Thickness(20),
        Spacing = 16,
        Children =
        {
            body,
            new StackPanel { Orientation = Orientation.Horizontal, Spacing = 8, HorizontalAlignment = HorizontalAlignment.Right, Children = { second, first } },
        },
    };
}
