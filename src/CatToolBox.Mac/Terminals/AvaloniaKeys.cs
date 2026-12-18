using Avalonia.Input;
using CatToolBox.App.Terminals;

namespace CatToolBox.Mac.Terminals;

/// <summary>Maps Avalonia input to the framework-neutral keys understood by <see cref="KeyEncoder"/>.</summary>
internal static class AvaloniaKeys
{
    internal static TerminalKey? ToTerminal(Key key) => key switch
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

    // Option produces text and dead keys on macOS. Leave it to TextInput and the IME, not the terminal's Alt/Meta prefix.
    internal static TerminalModifiers ToTerminal(KeyModifiers modifiers) =>
        (modifiers.HasFlag(KeyModifiers.Control) ? TerminalModifiers.Control : 0)
        | (modifiers.HasFlag(KeyModifiers.Shift) ? TerminalModifiers.Shift : 0)
        | (modifiers.HasFlag(KeyModifiers.Meta) ? TerminalModifiers.System : 0);
}
