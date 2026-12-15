using System.Text;

namespace CatToolBox.Core.Terminals;

/// <summary>One decoded line and the bytes it came from (terminator included).</summary>
public sealed record TextLine(string Text, byte[] Raw);

/// <summary>
/// Turns a stream of byte packets into lines. A UTF-8 character or a CRLF pair cut between two packets
/// is rejoined; a line longer than the limit is cut so one huge packet cannot become one huge row.
/// </summary>
public sealed class LineBuffer
{
    private readonly int _maxLineLength;
    private readonly Decoder _decoder = new UTF8Encoding(false).GetDecoder();
    private readonly StringBuilder _text = new();
    private readonly List<byte> _raw = [];
    private readonly char[] _chars = new char[4];
    private bool _skipLf;

    public LineBuffer(int maxLineLength = 4096) => _maxLineLength = Math.Max(1, maxLineLength);

    /// <summary>Text of the unfinished last line (a prompt such as "$ ").</summary>
    public string Pending => _text.ToString();

    public IReadOnlyList<TextLine> Append(ReadOnlySpan<byte> data)
    {
        var lines = new List<TextLine>();
        Span<byte> one = stackalloc byte[1];
        foreach (var b in data)
        {
            if (b == (byte)'\n' && _skipLf)
            {
                _skipLf = false;
                // The line ended by the CR came out earlier in this call: give it its LF too.
                // (If the pair was cut between packets that line is already gone; its Raw ends at the CR.)
                if (lines.Count > 0) lines[^1] = lines[^1] with { Raw = [.. lines[^1].Raw, b] };
                continue;
            }

            _skipLf = false;
            _raw.Add(b);
            if (b is (byte)'\n' or (byte)'\r')
            {
                _skipLf = b == (byte)'\r';
                lines.Add(Take());
                continue;
            }

            one[0] = b;
            var n = _decoder.GetChars(one, _chars, flush: false);
            _text.Append(_chars, 0, n);
            if (_text.Length >= _maxLineLength) lines.Add(Take());
        }

        return lines;
    }

    /// <summary>Returns and clears the unfinished line, or null when nothing is pending.</summary>
    public TextLine? Flush() => _text.Length == 0 && _raw.Count == 0 ? null : Take();

    private TextLine Take()
    {
        var line = new TextLine(_text.ToString(), _raw.ToArray());
        _text.Clear();
        _raw.Clear();
        return line;
    }
}
