using System.Text;
using CatToolBox.Core.Terminals;

namespace CatToolBox.App.Terminals;

/// <summary>
/// What a key press sends to a terminal. Keys that produce text (letters, digits, space, symbols, IME input) return null:
/// the text input event carries them, so they are not sent twice.
/// </summary>
public static class KeyEncoder
{
    /// <param name="ssh">An SSH shell wants a lone carriage return for Enter; other links use the line-ending setting.</param>
    /// <param name="appCursor">The device switched on "application cursor keys" (ESC [ ? 1 h): arrows, Home and End then use the ESC O forms.</param>
    public static byte[]? Encode(TerminalKey key, TerminalModifiers modifiers, bool ssh, NewLineMode newLine, bool appCursor = false)
    {
        // Ctrl+Shift+letter is for the page itself (copy, paste); Ctrl+Alt is AltGr on many keyboards; Alt+F4 closes the window.
        if (modifiers.HasFlag(TerminalModifiers.System)) return null;
        if (modifiers.HasFlag(TerminalModifiers.Control) && modifiers.HasFlag(TerminalModifiers.Alt)) return null;
        if (modifiers == (TerminalModifiers.Control | TerminalModifiers.Shift) && key is >= TerminalKey.A and <= TerminalKey.Z) return null;
        if (modifiers.HasFlag(TerminalModifiers.Alt) && key == TerminalKey.F4) return null;

        var number = 1 + (modifiers.HasFlag(TerminalModifiers.Shift) ? 1 : 0) + (modifiers.HasFlag(TerminalModifiers.Alt) ? 2 : 0) + (modifiers.HasFlag(TerminalModifiers.Control) ? 4 : 0);
        var modified = number > 1;

        // keys with an xterm form that can carry a modifier number
        var cursor = key switch { TerminalKey.Up => 'A', TerminalKey.Down => 'B', TerminalKey.Right => 'C', TerminalKey.Left => 'D', TerminalKey.Home => 'H', TerminalKey.End => 'F', _ => '\0' };
        if (cursor != '\0')
            return modified ? Esc($"[1;{number}{cursor}") : Esc((appCursor ? "O" : "[") + cursor);

        var tilde = key switch { TerminalKey.Insert => 2, TerminalKey.Delete => 3, TerminalKey.PageUp => 5, TerminalKey.PageDown => 6, TerminalKey.F5 => 15, TerminalKey.F6 => 17, TerminalKey.F7 => 18, TerminalKey.F8 => 19, TerminalKey.F9 => 20, TerminalKey.F10 => 21, TerminalKey.F11 => 23, TerminalKey.F12 => 24, _ => 0 };
        if (tilde != 0)
            return Esc(modified ? $"[{tilde};{number}~" : $"[{tilde}~");

        var ss3 = key switch { TerminalKey.F1 => 'P', TerminalKey.F2 => 'Q', TerminalKey.F3 => 'R', TerminalKey.F4 => 'S', _ => '\0' };
        if (ss3 != '\0')
            return Esc(modified ? $"[1;{number}{ss3}" : $"O{ss3}");

        if (modifiers == TerminalModifiers.Control)
        {
            return key switch
            {
                >= TerminalKey.A and <= TerminalKey.Z => [(byte)(key - TerminalKey.A + 1)],
                TerminalKey.Space or TerminalKey.D2 => [0],
                TerminalKey.OemOpenBrackets => [0x1B],
                TerminalKey.OemBackslash or TerminalKey.OemPipe => [0x1C],
                TerminalKey.OemCloseBrackets => [0x1D],
                TerminalKey.Back => [8],
                _ => null,
            };
        }

        // Alt + a character: ESC, then the character (what shells call Meta)
        if (modifiers is TerminalModifiers.Alt or (TerminalModifiers.Alt | TerminalModifiers.Shift))
        {
            var shift = modifiers.HasFlag(TerminalModifiers.Shift);
            return key switch
            {
                >= TerminalKey.A and <= TerminalKey.Z => [0x1B, (byte)((shift ? 'A' : 'a') + (key - TerminalKey.A))],
                >= TerminalKey.D0 and <= TerminalKey.D9 when !shift => [0x1B, (byte)('0' + (key - TerminalKey.D0))],
                TerminalKey.Back => [0x1B, 0x7F],
                TerminalKey.Enter => [0x1B, .. EnterBytes(ssh, newLine)],
                TerminalKey.Tab => [0x1B, 9],
                TerminalKey.Escape => [0x1B, 0x1B],
                TerminalKey.Space => [0x1B, (byte)' '],
                _ => null,
            };
        }

        if (modifiers is not (TerminalModifiers.None or TerminalModifiers.Shift))
            return null;

        return key switch
        {
            TerminalKey.Enter => EnterBytes(ssh, newLine),
            TerminalKey.Back => [0x7F],
            TerminalKey.Tab => modifiers == TerminalModifiers.Shift ? Esc("[Z") : [9],
            TerminalKey.Escape => [0x1B],
            _ => null,
        };
    }

    /// <summary>What Enter sends (also used for each line break of pasted text).</summary>
    public static byte[] EnterBytes(bool ssh, NewLineMode newLine) => ssh ? [13] : newLine.Bytes();

    private static byte[] Esc(string rest) => [0x1B, .. Encoding.ASCII.GetBytes(rest)];
}
