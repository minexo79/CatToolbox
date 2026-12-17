using System.Windows.Input;

namespace CatToolBox.App.Terminals;

/// <summary>WPF key codes → the framework-neutral keys of <see cref="KeyEncoder"/>. A key it does not know maps to null (not a terminal key).</summary>
public static class WpfKeys
{
    public static TerminalKey? ToTerminal(Key key) => key switch
    {
        >= Key.A and <= Key.Z => TerminalKey.A + (key - Key.A),
        >= Key.D0 and <= Key.D9 => TerminalKey.D0 + (key - Key.D0),
        >= Key.F1 and <= Key.F12 => TerminalKey.F1 + (key - Key.F1),
        Key.Up => TerminalKey.Up,
        Key.Down => TerminalKey.Down,
        Key.Left => TerminalKey.Left,
        Key.Right => TerminalKey.Right,
        Key.Home => TerminalKey.Home,
        Key.End => TerminalKey.End,
        Key.PageUp => TerminalKey.PageUp,
        Key.PageDown => TerminalKey.PageDown,
        Key.Insert => TerminalKey.Insert,
        Key.Delete => TerminalKey.Delete,
        Key.Enter => TerminalKey.Enter,
        Key.Back => TerminalKey.Back,
        Key.Tab => TerminalKey.Tab,
        Key.Escape => TerminalKey.Escape,
        Key.Space => TerminalKey.Space,
        Key.OemOpenBrackets => TerminalKey.OemOpenBrackets,
        Key.OemCloseBrackets => TerminalKey.OemCloseBrackets,
        Key.OemPipe => TerminalKey.OemPipe,
        Key.OemBackslash => TerminalKey.OemBackslash,
        _ => null,
    };

    public static TerminalModifiers ToTerminal(ModifierKeys modifiers) =>
        (modifiers.HasFlag(ModifierKeys.Alt) ? TerminalModifiers.Alt : 0)
        | (modifiers.HasFlag(ModifierKeys.Control) ? TerminalModifiers.Control : 0)
        | (modifiers.HasFlag(ModifierKeys.Shift) ? TerminalModifiers.Shift : 0)
        | (modifiers.HasFlag(ModifierKeys.Windows) ? TerminalModifiers.System : 0);
}
