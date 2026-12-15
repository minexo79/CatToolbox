using System.Globalization;
using System.Text;

namespace CatToolBox.Core.Terminals;

/// <summary>Colours are 0–15 palette indexes; null is the terminal default.</summary>
public sealed record AnsiStyle(int? Foreground, int? Background, bool Bold)
{
    public static AnsiStyle Default { get; } = new(null, null, false);
}

public sealed record AnsiRun(string Text, AnsiStyle Style);

/// <summary>
/// Reads text with ANSI escapes and returns styled runs. Only SGR colours and bold are honoured;
/// every other escape sequence (cursor moves, clear screen, …) is swallowed so it never shows as junk.
/// Style and a half-received escape sequence are kept between <see cref="Feed"/> calls.
/// </summary>
public sealed class AnsiParser
{
    private enum Mode { Text, Escape, Csi, Other }

    private AnsiStyle _style = AnsiStyle.Default;
    private Mode _mode = Mode.Text;
    private readonly StringBuilder _params = new();

    public IReadOnlyList<AnsiRun> Feed(string text)
    {
        var runs = new List<AnsiRun>();
        var run = new StringBuilder();

        void EndRun()
        {
            if (run.Length == 0) return;
            runs.Add(new AnsiRun(run.ToString(), _style));
            run.Clear();
        }

        foreach (var c in text)
        {
            switch (_mode)
            {
                case Mode.Text:
                    if (c == '\e') _mode = Mode.Escape;
                    else run.Append(c);
                    break;
                case Mode.Escape:
                    if (c == '[') { _mode = Mode.Csi; _params.Clear(); }
                    else if (c == ']' || c == 'P') _mode = Mode.Other; // string sequences: skip to terminator
                    else _mode = Mode.Text;                            // two-character escape such as ESC c
                    break;
                case Mode.Csi:
                    if (c is >= '@' and <= '~')
                    {
                        if (c == 'm')
                        {
                            EndRun();
                            _style = ApplySgr(_style, _params.ToString());
                        }

                        _mode = Mode.Text;
                    }
                    else
                    {
                        _params.Append(c);
                    }

                    break;
                case Mode.Other:
                    if (c is '\a' or '\\') _mode = Mode.Text;
                    break;
            }
        }

        EndRun();
        return runs;
    }

    private static AnsiStyle ApplySgr(AnsiStyle style, string parameters)
    {
        var codes = parameters.Length == 0
            ? [0]
            : parameters.Split(';').Select(p => int.TryParse(p, NumberStyles.None, CultureInfo.InvariantCulture, out var n) ? n : 0).ToArray();

        for (var i = 0; i < codes.Length; i++)
        {
            var code = codes[i];
            switch (code)
            {
                case 0: style = AnsiStyle.Default; break;
                case 1: style = style with { Bold = true }; break;
                case 22: style = style with { Bold = false }; break;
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
