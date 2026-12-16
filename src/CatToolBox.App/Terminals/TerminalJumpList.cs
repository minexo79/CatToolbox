using System.Windows;
using System.Windows.Shell;
using CatToolBox.App.Localization;

namespace CatToolBox.App.Terminals;

/// <summary>The "new serial monitor window" / "new text console window" entries shown when the taskbar icon is right-clicked.</summary>
public static class TerminalJumpList
{
    public static void Register(Application app)
    {
        Apply(app);
        Translator.Instance.LanguageChanged += (_, _) => app.Dispatcher.BeginInvoke(() => Apply(app));
    }

    private static void Apply(Application app)
    {
        var list = new JumpList();
        list.JumpItems.Add(Task("JumpList.NewMonitor", TerminalLaunch.NewMonitor));
        list.JumpItems.Add(Task("JumpList.NewConsole", TerminalLaunch.NewConsole));
        JumpList.SetJumpList(app, list);
        list.Apply();
    }

    private static JumpTask Task(string key, string argument) => new()
    {
        Title = Translator.Instance.Get(key),
        Arguments = argument,
        ApplicationPath = Environment.ProcessPath,
        IconResourcePath = Environment.ProcessPath,
    };
}
