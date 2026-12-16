using System.Windows;
using AdonisUI.Controls;
using CatToolBox.App.Localization;

namespace CatToolBox.App.Views.Terminals;

/// <summary>A small modal popup asking for the SSH password (or key passphrase) of one connection.</summary>
public partial class SshLoginDialog : AdonisWindow
{
    public SshLoginDialog(string host, int port, string user, bool passphrase)
    {
        InitializeComponent();
        Owner = CatToolBox.App.Terminals.DialogOwner.Current;
        var translator = Translator.Instance;
        Title = translator.Get("Terminal.Login.Title");
        Prompt.Text = translator.Get(passphrase ? "Terminal.Login.Passphrase" : "Terminal.Login.Password", user, host, port);
        Loaded += (_, _) => SecretBox.Focus();
    }

    /// <summary>What was typed; only meaningful after the dialog returned true.</summary>
    public string Secret { get; private set; } = "";

    private void OnConnect(object sender, RoutedEventArgs e)
    {
        Secret = SecretBox.Password;
        DialogResult = true;
    }
}
