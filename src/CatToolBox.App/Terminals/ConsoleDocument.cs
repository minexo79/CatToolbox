using System.Collections.ObjectModel;
using System.Text;
using CommunityToolkit.Mvvm.ComponentModel;
using CatToolBox.Core.Terminals;

namespace CatToolBox.App.Terminals;

/// <summary>
/// One line of the console, kept as cells (a character and its style each) so a terminal can overwrite, erase and delete
/// in the middle of it. <see cref="Runs"/> is the drawable form, replaced (never edited) on every change so a binding redraws.
/// </summary>
public sealed class ConsoleLine : ObservableObject
{
    private readonly List<char> _chars = [];
    private readonly List<AnsiStyle> _styles = [];
    private IReadOnlyList<AnsiRun> _runs = [];

    public ConsoleLine(bool isInfo = false) => IsInfo = isInfo;

    /// <summary>A message from the app (a connection error), not data from the device.</summary>
    public bool IsInfo { get; }

    /// <summary>The text without any cursor.</summary>
    public string Text => new([.. _chars]);

    public int Length => _chars.Count;

    /// <summary>Column of the cursor when it is on this line and shown, else null.</summary>
    public int? CursorColumn { get; set; }

    public IReadOnlyList<AnsiRun> Runs
    {
        get => _runs;
        private set => SetProperty(ref _runs, value);
    }

    public void Write(int column, char c, AnsiStyle style)
    {
        while (_chars.Count < column) { _chars.Add(' '); _styles.Add(AnsiStyle.Default); }
        if (column == _chars.Count) { _chars.Add(c); _styles.Add(style); }
        else { _chars[column] = c; _styles[column] = style; }
    }

    public void EraseToEnd(int column)
    {
        if (column >= _chars.Count) return;
        _chars.RemoveRange(column, _chars.Count - column);
        _styles.RemoveRange(column, _styles.Count - column);
    }

    /// <summary>Blanks everything up to and including <paramref name="column"/>.</summary>
    public void EraseToStart(int column)
    {
        for (var i = 0; i <= column && i < _chars.Count; i++) { _chars[i] = ' '; _styles[i] = AnsiStyle.Default; }
    }

    public void EraseAll() => EraseToEnd(0);

    public void DeleteChars(int column, int count)
    {
        if (column >= _chars.Count) return;
        count = Math.Min(count, _chars.Count - column);
        _chars.RemoveRange(column, count);
        _styles.RemoveRange(column, count);
    }

    public void InsertBlanks(int column, int count)
    {
        if (column >= _chars.Count) return;
        _chars.InsertRange(column, Enumerable.Repeat(' ', count));
        _styles.InsertRange(column, Enumerable.Repeat(AnsiStyle.Default, count));
    }

    /// <summary>Rebuilds <see cref="Runs"/> (and tells the view) after the cells or the cursor changed.</summary>
    public void Refresh()
    {
        var runs = new List<AnsiRun>();
        var text = new StringBuilder();
        AnsiStyle? current = null;

        void Flush()
        {
            if (text.Length > 0 && current is not null) runs.Add(new AnsiRun(text.ToString(), current));
            text.Clear();
        }

        var length = _chars.Count;
        var cursor = CursorColumn;
        for (var i = 0; i <= length; i++)
        {
            if (cursor == i)
            {
                Flush();
                current = null;
                runs.Add(new AnsiRun(i < length ? _chars[i].ToString() : " ", ConsoleDocument.CursorStyle));
                continue;
            }

            if (i == length) break;
            if (current != _styles[i]) { Flush(); current = _styles[i]; }
            text.Append(_chars[i]);
        }

        Flush();
        Runs = runs;
        OnPropertyChanged(nameof(Text));
    }
}

/// <summary>
/// The screen of the text console: a stream of lines that behaves like a terminal. Text is written at the cursor;
/// CR, LF, backspace and tab move it; colour codes style it; erase, cursor-left/right and delete-character let a remote shell
/// edit the line being typed. Anything that needs a full screen (cursor up, absolute positions) is ignored.
/// What the user types is not drawn here: the remote side echoes it, as on a real terminal.
/// </summary>
public sealed class ConsoleDocument
{
    /// <summary>How the cursor is drawn: black on white (reverse video).</summary>
    public static AnsiStyle CursorStyle { get; } = new(0, 7, false);

    private readonly AnsiParser _parser = new();
    private readonly HashSet<ConsoleLine> _dirty = [];
    private ConsoleLine? _current;
    private ConsoleLine? _cursorLine;
    private int _column;
    private bool _cursorVisible;

    public ObservableCollection<ConsoleLine> Lines { get; } = [];

    /// <summary>Most lines kept; the oldest are dropped.</summary>
    public int MaxLines { get; set; } = 10_000;

    /// <summary>A line longer than this wraps onto the next one, so one endless line cannot swamp the view.</summary>
    public int MaxColumns { get; set; } = 4096;

    /// <summary>Whether to draw the cursor (on while connected). Turning it on makes sure there is a line to put it on.</summary>
    public bool CursorVisible
    {
        get => _cursorVisible;
        set
        {
            _cursorVisible = value;
            if (value && _current is null) NewLine();
            ShowCursor();
        }
    }

    public void Append(RowDirection direction, string text)
    {
        switch (direction)
        {
            case RowDirection.Tx:
                return;
            case RowDirection.Info:
                _current = null;
                _column = 0;
                var info = new ConsoleLine(isInfo: true);
                Lines.Add(info);
                foreach (var c in text) info.Write(info.Length, c, AnsiStyle.Default);
                _dirty.Add(info);
                break;
            default:
                foreach (var token in _parser.Tokenize(text)) Apply(token);
                break;
        }

        while (Lines.Count > Math.Max(1, MaxLines)) Lines.RemoveAt(0);
        ShowCursor();
    }

    public void Clear()
    {
        _current = null;
        _cursorLine = null;
        _column = 0;
        _dirty.Clear();
        Lines.Clear();
        if (_cursorVisible) NewLine();
        ShowCursor();
    }

    private void Apply(AnsiToken token)
    {
        switch (token)
        {
            case AnsiText t:
                foreach (var c in t.Text) Put(c, t.Style);
                break;
            case AnsiControl c:
                Control(c.Char);
                break;
            case AnsiCsi csi:
                Csi(csi);
                break;
        }
    }

    private void Put(char c, AnsiStyle style)
    {
        if (_column >= MaxColumns) NewLine();
        Line().Write(_column++, c, style);
        _dirty.Add(_current!);
    }

    private void Control(char c)
    {
        switch (c)
        {
            case '\r': _column = 0; break;
            case '\n': NewLine(); break;
            case '\b': _column = Math.Max(0, _column - 1); break;
            case '\t': _column = Math.Min(MaxColumns, (_column / 8 + 1) * 8); break;
        }
    }

    private void Csi(AnsiCsi csi)
    {
        var n = csi.Args.Count > 0 ? csi.Args[0] : 0;
        var count = Math.Max(1, n);
        switch (csi.Final)
        {
            case 'K':
                var line = Line();
                if (n == 0) line.EraseToEnd(_column);
                else if (n == 1) line.EraseToStart(_column);
                else if (n == 2) line.EraseAll();
                _dirty.Add(line);
                break;
            case 'C': _column = Math.Min(MaxColumns, _column + count); break;
            case 'D': _column = Math.Max(0, _column - count); break;
            case 'G': _column = Math.Clamp(count - 1, 0, MaxColumns); break;
            case 'P': Line().DeleteChars(_column, count); _dirty.Add(_current!); break;
            case '@': Line().InsertBlanks(_column, count); _dirty.Add(_current!); break;
            case 'J' when n is 2 or 3:
                Lines.Clear();
                _dirty.Clear();
                _current = null;
                _cursorLine = null;
                _column = 0;
                break;
        }
    }

    private ConsoleLine Line()
    {
        if (_current is null) NewLine();
        return _current!;
    }

    private void NewLine()
    {
        _current = new ConsoleLine();
        _column = 0;
        Lines.Add(_current);
        _dirty.Add(_current);
    }

    /// <summary>Moves the cursor mark to where it is now and redraws every line that changed.</summary>
    private void ShowCursor()
    {
        if (_cursorLine is not null && !ReferenceEquals(_cursorLine, _current))
        {
            _cursorLine.CursorColumn = null;
            _dirty.Add(_cursorLine);
        }

        _cursorLine = _cursorVisible ? _current : null;
        if (_current is not null) _current.CursorColumn = _cursorVisible ? _column : null;
        if (_current is not null) _dirty.Add(_current);

        foreach (var line in _dirty) line.Refresh();
        _dirty.Clear();
    }
}
