using System.Windows;
using System.Windows.Shell;
using CatToolBox.App.Localization;
using CatToolBox.App.Startup;

namespace CatToolBox.App.Terminals;

/// <summary>The taskbar icon's right-click entries: the <see cref="AppMenu"/> items that have a command-line switch.</summary>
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
        foreach (var (_, key, argument) in AppMenu.Items)
            if (argument is not null)
                list.JumpItems.Add(Task(key, argument));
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
