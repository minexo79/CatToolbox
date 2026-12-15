using System.Globalization;
using System.Text;

namespace CatToolBox.Core.Terminals;

/// <summary>Colours are 0–15 palette indexes; null is the terminal default. Reverse swaps foreground and background.</summary>
public sealed record AnsiStyle(int? Foreground, int? Background, bool Bold, bool Reverse = false)
{
    public static AnsiStyle Default { get; } = new(null, null, false);
}

public sealed record AnsiRun(string Text, AnsiStyle Style);

/// <summary>One piece of a terminal stream. Colour codes are not tokens: they change the style of the text that follows.</summary>
public abstract record AnsiToken;

/// <summary>Printable text in one style.</summary>
public sealed record AnsiText(string Text, AnsiStyle Style) : AnsiToken;

/// <summary>A control character such as CR, LF, BS or TAB.</summary>
public sealed record AnsiControl(char Char) : AnsiToken;

/// <summary>A non-colour control sequence (<c>ESC [ … final</c>), e.g. erase line (K) or cursor left (D). A missing number reads as 0.</summary>
public sealed record AnsiCsi(char Final, IReadOnlyList<int> Args) : AnsiToken;

/// <summary>A short escape sequence (<c>ESC x</c>) that moves the cursor or the screen: 7 / 8 save and restore the cursor, M reverse index, D / E line feed.</summary>
public sealed record AnsiEscape(char Final) : AnsiToken;

/// <summary>
/// Reads a terminal stream. <see cref="Tokenize"/> returns text, control characters and control sequences in order, so a
/// screen can act on them; <see cref="Feed"/> returns just the styled text (every sequence swallowed).
/// Style and a half-received escape sequence are kept between calls.
/// </summary>
public sealed class AnsiParser
{
    private enum Mode { Text, Escape, Csi, StringSequence, Charset }

    private AnsiStyle _style = AnsiStyle.Default;
    private char _designate;          // which character set ESC ( / ESC ) is choosing
    private bool _lineDrawing;        // G0 is the DEC line-drawing set: letters become box characters
    private Mode _mode = Mode.Text;
    private readonly StringBuilder _params = new();

    public IReadOnlyList<AnsiToken> Tokenize(string text)
    {
        var tokens = new List<AnsiToken>();
        var run = new StringBuilder();

        void EndRun()
        {
            if (run.Length == 0) return;
            tokens.Add(new AnsiText(run.ToString(), _style));
            run.Clear();
        }

        foreach (var c in text)
        {
            switch (_mode)
            {
                case Mode.Text:
                    if (c == '\e') _mode = Mode.Escape;
                    else if (c < ' ' || c == '\x7F')
                    {
                        EndRun();
                        tokens.Add(new AnsiControl(c));
                    }
                    else run.Append(_lineDrawing ? Graphic(c) : c);
                    break;
                case Mode.Escape:
                    if (c == '[') { _mode = Mode.Csi; _params.Clear(); }
                    else if (c is ']' or 'P') _mode = Mode.StringSequence; // window title and the like: skip to the terminator
                    else if (c is '(' or ')') { _mode = Mode.Charset; _designate = c; }   // ESC ( B: one more character belongs to it
                    else
                    {
                        EndRun();
                        tokens.Add(new AnsiEscape(c));                     // two-character escape such as ESC 7 or ESC M
                        _mode = Mode.Text;
                    }
                    break;
                case Mode.Csi:
                    if (c is >= '@' and <= '~')
                    {
                        EndRun();
                        var args = ParseArgs(_params.ToString());
                        if (c == 'm') _style = ApplySgr(_style, args);
                        else tokens.Add(new AnsiCsi(c, _params.Length == 0 ? [] : args));
                        _mode = Mode.Text;
                    }
                    else _params.Append(c);
                    break;
                case Mode.StringSequence:
                    if (c is '\a' or '\\') _mode = Mode.Text;
                    break;
                case Mode.Charset:
                    if (_designate == '(') { EndRun(); _lineDrawing = c == '0'; }
                    _mode = Mode.Text;
                    break;
            }
        }

        EndRun();
        return tokens;
    }

    // The DEC special graphics set: what ncurses / whiptail use to draw boxes.
    private static char Graphic(char c) => c switch
    {
        'j' => '┘', 'k' => '┐', 'l' => '┌', 'm' => '└', 'n' => '┼', 'q' => '─', 't' => '├', 'u' => '┤', 'v' => '┴', 'w' => '┬', 'x' => '│',
        'a' => '▒', '`' => '◆', 'f' => '°', 'g' => '±', '~' => '·', 'y' => '≤', 'z' => '≥', '{' => 'π', '|' => '≠', '}' => '£', '0' => '█',
        _ => c,
    };

    public IReadOnlyList<AnsiRun> Feed(string text)
    {
        var runs = new List<AnsiRun>();

        void Add(string piece, AnsiStyle style)
        {
            if (runs.Count > 0 && runs[^1].Style == style) runs[^1] = runs[^1] with { Text = runs[^1].Text + piece };
            else runs.Add(new AnsiRun(piece, style));
        }

        foreach (var token in Tokenize(text))
        {
            switch (token)
            {
                case AnsiText t: Add(t.Text, t.Style); break;
                case AnsiControl c: Add(c.Char.ToString(), _style); break;
            }
        }

        return runs;
    }

    private static int[] ParseArgs(string parameters) =>
        parameters.TrimStart('?', '>', '=').Split(';')
            .Select(p => int.TryParse(p, NumberStyles.None, CultureInfo.InvariantCulture, out var n) ? n : 0)
            .ToArray();

    private static AnsiStyle ApplySgr(AnsiStyle style, int[] given)
    {
        var codes = given.Length == 0 ? [0] : given;
        for (var i = 0; i < codes.Length; i++)
        {
            var code = codes[i];
            switch (code)
            {
                case 0: style = AnsiStyle.Default; break;
                case 1: style = style with { Bold = true }; break;
                case 7: style = style with { Reverse = true }; break;
                case 22: style = style with { Bold = false }; break;
                case 27: style = style with { Reverse = false }; break;
                case >= 30 and <= 37: style = style with { Foreground = code - 30 }; break;
                case 39: style = style with { Foreground = null }; break;
                case >= 40 and <= 47: style = style with { Background = code - 40 }; break;
                case 49: style = style with { Background = null }; break;
                case >= 90 and <= 97: style = style with { Foreground = code - 90 + 8 }; break;
                case >= 100 and <= 107: style = style with { Background = code - 100 + 8 }; break;
                case 38 or 48:
                    // 38;5;n and 38;2;r;g;b: skip their arguments so they are not read as other codes.
                    if (i + 1 < codes.Length) i += codes[i + 1] == 5 ? 2 : codes[i + 1] == 2 ? 4 : 0;
                    break;
            }
        }

        return style;
    }
}
