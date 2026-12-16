namespace CatToolBox.App.Terminals;

public enum TerminalWindowKind { SerialMonitor, TextConsole }

/// <summary>The command-line switches behind the two entries in the taskbar icon's right-click menu.</summary>
public static class TerminalLaunch
{
    public const string NewMonitor = "--new-monitor";
    public const string NewConsole = "--new-console";

    public static TerminalWindowKind? Parse(string[] args) =>
        args.Contains(NewMonitor) ? TerminalWindowKind.SerialMonitor
        : args.Contains(NewConsole) ? TerminalWindowKind.TextConsole
        : null;
}
