using System.Text;
using System.Windows.Input;
using CatToolBox.Core.Terminals;

namespace CatToolBox.App.Terminals;

/// <summary>
/// What a key press sends to a terminal. Keys that produce text (letters, digits, space, symbols, IME input) return null:
/// the text input event carries them, so they are not sent twice.
/// </summary>
public static class KeyEncoder
{
    /// <param name="ssh">An SSH shell wants a lone carriage return for Enter; other links use the line-ending setting.</param>
    public static byte[]? Encode(Key key, ModifierKeys modifiers, bool ssh, NewLineMode newLine)
    {
        if (modifiers == ModifierKeys.Control)
            return key is >= Key.A and <= Key.Z ? [(byte)(key - Key.A + 1)] : null;
        if (modifiers is not (ModifierKeys.None or ModifierKeys.Shift))
            return null;

        return key switch
        {
            Key.Enter => EnterBytes(ssh, newLine),
            Key.Back => [0x7F],
            Key.Tab => modifiers == ModifierKeys.Shift ? Esc("[Z") : [9],
            Key.Escape => [0x1B],
            Key.Up => Esc("[A"),
            Key.Down => Esc("[B"),
            Key.Right => Esc("[C"),
            Key.Left => Esc("[D"),
            Key.Home => Esc("[H"),
            Key.End => Esc("[F"),
            Key.Insert => Esc("[2~"),
            Key.Delete => Esc("[3~"),
            Key.PageUp => Esc("[5~"),
            Key.PageDown => Esc("[6~"),
            Key.F1 => Esc("OP"),
            Key.F2 => Esc("OQ"),
            Key.F3 => Esc("OR"),
            Key.F4 => Esc("OS"),
            Key.F5 => Esc("[15~"),
            Key.F6 => Esc("[17~"),
            Key.F7 => Esc("[18~"),
            Key.F8 => Esc("[19~"),
            Key.F9 => Esc("[20~"),
            Key.F10 => Esc("[21~"),
            Key.F11 => Esc("[23~"),
            Key.F12 => Esc("[24~"),
            _ => null,
        };
    }

    /// <summary>What Enter sends (also used for each line break of pasted text).</summary>
    public static byte[] EnterBytes(bool ssh, NewLineMode newLine) => ssh ? [13] : newLine.Bytes();

    private static byte[] Esc(string rest) => [0x1B, .. Encoding.ASCII.GetBytes(rest)];
}
