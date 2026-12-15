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
    /// <param name="appCursor">The device switched on "application cursor keys" (ESC [ ? 1 h): arrows, Home and End then use the ESC O forms.</param>
    public static byte[]? Encode(Key key, ModifierKeys modifiers, bool ssh, NewLineMode newLine, bool appCursor = false)
    {
        // Ctrl+Shift+letter is for the page itself (copy, paste); Ctrl+Alt is AltGr on many keyboards; Alt+F4 closes the window.
        if (modifiers.HasFlag(ModifierKeys.Windows)) return null;
        if (modifiers.HasFlag(ModifierKeys.Control) && modifiers.HasFlag(ModifierKeys.Alt)) return null;
        if (modifiers == (ModifierKeys.Control | ModifierKeys.Shift) && key is >= Key.A and <= Key.Z) return null;
        if (modifiers.HasFlag(ModifierKeys.Alt) && key == Key.F4) return null;

        var number = 1 + (modifiers.HasFlag(ModifierKeys.Shift) ? 1 : 0) + (modifiers.HasFlag(ModifierKeys.Alt) ? 2 : 0) + (modifiers.HasFlag(ModifierKeys.Control) ? 4 : 0);
        var modified = number > 1;

        // keys with an xterm form that can carry a modifier number
        var cursor = key switch { Key.Up => 'A', Key.Down => 'B', Key.Right => 'C', Key.Left => 'D', Key.Home => 'H', Key.End => 'F', _ => '\0' };
        if (cursor != '\0')
            return modified ? Esc($"[1;{number}{cursor}") : Esc((appCursor ? "O" : "[") + cursor);

        var tilde = key switch { Key.Insert => 2, Key.Delete => 3, Key.PageUp => 5, Key.PageDown => 6, Key.F5 => 15, Key.F6 => 17, Key.F7 => 18, Key.F8 => 19, Key.F9 => 20, Key.F10 => 21, Key.F11 => 23, Key.F12 => 24, _ => 0 };
        if (tilde != 0)
            return Esc(modified ? $"[{tilde};{number}~" : $"[{tilde}~");

        var ss3 = key switch { Key.F1 => 'P', Key.F2 => 'Q', Key.F3 => 'R', Key.F4 => 'S', _ => '\0' };
        if (ss3 != '\0')
            return Esc(modified ? $"[1;{number}{ss3}" : $"O{ss3}");

        if (modifiers == ModifierKeys.Control)
        {
            return key switch
            {
                >= Key.A and <= Key.Z => [(byte)(key - Key.A + 1)],
                Key.Space or Key.D2 => [0],
                Key.OemOpenBrackets => [0x1B],
                Key.OemBackslash or Key.OemPipe => [0x1C],
                Key.OemCloseBrackets => [0x1D],
                Key.Back => [8],
                _ => null,
            };
        }

        // Alt + a character: ESC, then the character (what shells call Meta)
        if (modifiers is ModifierKeys.Alt or (ModifierKeys.Alt | ModifierKeys.Shift))
        {
            var shift = modifiers.HasFlag(ModifierKeys.Shift);
            return key switch
            {
                >= Key.A and <= Key.Z => [0x1B, (byte)((shift ? 'A' : 'a') + (key - Key.A))],
                >= Key.D0 and <= Key.D9 when !shift => [0x1B, (byte)('0' + (key - Key.D0))],
                Key.Back => [0x1B, 0x7F],
                Key.Enter => [0x1B, .. EnterBytes(ssh, newLine)],
                Key.Tab => [0x1B, 9],
                Key.Escape => [0x1B, 0x1B],
                Key.Space => [0x1B, (byte)' '],
                _ => null,
            };
        }

        if (modifiers is not (ModifierKeys.None or ModifierKeys.Shift))
            return null;

        return key switch
        {
            Key.Enter => EnterBytes(ssh, newLine),
            Key.Back => [0x7F],
            Key.Tab => modifiers == ModifierKeys.Shift ? Esc("[Z") : [9],
            Key.Escape => [0x1B],
            _ => null,
        };
    }

    /// <summary>What Enter sends (also used for each line break of pasted text).</summary>
    public static byte[] EnterBytes(bool ssh, NewLineMode newLine) => ssh ? [13] : newLine.Bytes();

    private static byte[] Esc(string rest) => [0x1B, .. Encoding.ASCII.GetBytes(rest)];
}
