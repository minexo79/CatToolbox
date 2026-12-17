using System.Collections.ObjectModel;
using System.Text;
using CommunityToolkit.Mvvm.ComponentModel;
using CatToolBox.Core.Terminals;

namespace CatToolBox.App.Terminals;

/// <summary>A place in the console text: a line and how many of its characters come before it.</summary>
public readonly record struct ConsolePoint(ConsoleLine Line, int Column);

/// <summary>
/// One line of the console, kept as cells (a character and its style each) so a terminal can overwrite, erase and delete
/// in the middle of it. <see cref="Runs"/> is the drawable form, replaced (never edited) on every change so a binding redraws.
/// </summary>
public sealed class ConsoleLine : ObservableObject
{
    private readonly List<char> _chars = [];
    private readonly List<AnsiStyle> _styles = [];
    private IReadOnlyList<AnsiRun> _runs = [];

    public ConsoleLine(bool isInfo = false, bool noWrap = false)
    {
        IsInfo = isInfo;
        NoWrap = noWrap;
    }

    /// <summary>A row of the full-screen grid: never wrapped, so the columns stay lined up.</summary>
    public bool NoWrap { get; }

    /// <summary>A message from the app (a connection error), not data from the device.</summary>
    public bool IsInfo { get; }

    /// <summary>The text without any cursor.</summary>
    public string Text => new([.. _chars]);

    public int Length => _chars.Count;

    /// <summary>Column of the cursor when it is on this line and shown, else null.</summary>
    public int? CursorColumn { get; set; }

    /// <summary>The selected characters of this line (end exclusive), or null.</summary>
    public (int Start, int End)? Selection { get; set; }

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
            var style = Selection is var (from, to) && i >= from && i < to ? ConsoleDocument.SelectionStyle : _styles[i];
            if (current != style) { Flush(); current = style; }
            text.Append(_chars[i]);
        }

        Flush();
        Runs = runs;
        OnPropertyChanged(nameof(Text));
    }
}

/// <summary>
/// The screen of the text console. Normally a stream of lines that behaves like a terminal: text is written at the cursor;
/// CR, LF, backspace and tab move it; colour codes style it; erase, cursor-left/right and delete-character let a remote shell
/// edit the line being typed.
/// When the device switches to the alternate screen (ESC [ ? 1049 h, as raspi-config, htop, vim or less do) the document becomes
/// a fixed grid of <see cref="ScreenRows"/> x <see cref="ScreenColumns"/> cells with absolute cursor positioning, scroll regions,
/// insert / delete line and so on; leaving it brings the shell lines back. Not covered: wide (CJK) characters take one cell,
/// mouse reporting, and the rarely used modes.
/// What the user types is not drawn here: the remote side echoes it, as on a real terminal.
/// </summary>
public sealed class ConsoleDocument
{
    /// <summary>How the cursor is drawn: black on white (reverse video).</summary>
    public static AnsiStyle CursorStyle { get; } = new(0, 7, false);

    /// <summary>How selected text is drawn: white on blue.</summary>
    public static AnsiStyle SelectionStyle { get; } = new(15, 4, false);

    private ConsolePoint? _anchor, _caret;
    private readonly List<ConsoleLine> _marked = [];

    public bool HasSelection => _anchor is not null;

    /// <summary>Selects the text between two places, in either order. An empty range selects nothing.</summary>
    public void Select(ConsolePoint anchor, ConsolePoint caret)
    {
        _anchor = anchor == caret ? null : anchor;
        _caret = anchor == caret ? null : caret;
        RedrawSelection();
    }

    public void ClearSelection()
    {
        if (_anchor is null && _marked.Count == 0) return;
        (_anchor, _caret) = (null, null);
        RedrawSelection();
    }

    public void SelectAll()
    {
        if (Lines.Count == 0) return;
        Select(new ConsolePoint(Lines[0], 0), new ConsolePoint(Lines[^1], Lines[^1].Length));
    }

    /// <summary>Selects the run of non-blank characters around a place (double click).</summary>
    public void SelectWord(ConsolePoint at)
    {
        var text = at.Line.Text;
        var start = Math.Min(at.Column, text.Length);
        var end = start;
        while (start > 0 && !char.IsWhiteSpace(text[start - 1])) start--;
        while (end < text.Length && !char.IsWhiteSpace(text[end])) end++;
        Select(at with { Column = start }, at with { Column = end });
    }

    /// <summary>The selected text, blanks at the end of each line dropped; empty when nothing is selected.</summary>
    public string SelectedText()
    {
        if (SelectionBounds() is not var (first, from, last, to)) return "";
        var rows = new List<string>();
        for (var i = first; i <= last; i++)
        {
            var text = Lines[i].Text;
            var start = i == first ? Math.Min(from, text.Length) : 0;
            var end = i == last ? Math.Min(to, text.Length) : text.Length;
            rows.Add(text[start..Math.Max(start, end)].TrimEnd(' '));
        }

        return string.Join(Environment.NewLine, rows);
    }

    private (int First, int From, int Last, int To)? SelectionBounds()
    {
        if (_anchor is not { } a || _caret is not { } b) return null;
        int ia = Lines.IndexOf(a.Line), ib = Lines.IndexOf(b.Line);
        if (ia < 0 || ib < 0) return null;
        return ia < ib || ia == ib && a.Column <= b.Column ? (ia, a.Column, ib, b.Column) : (ib, b.Column, ia, a.Column);
    }

    /// <summary>Puts the selection marks on the lines it covers now and queues those whose look changed. Drops a selection whose lines are gone.</summary>
    private void MarkSelection()
    {
        var before = _marked.ToDictionary(line => line, line => line.Selection);
        foreach (var line in _marked) line.Selection = null;
        _marked.Clear();

        if (SelectionBounds() is var (first, from, last, to))
        {
            for (var i = first; i <= last; i++)
            {
                Lines[i].Selection = (i == first ? from : 0, i == last ? to : int.MaxValue);
                _marked.Add(Lines[i]);
                if (!before.TryGetValue(Lines[i], out var old) || old != Lines[i].Selection) _dirty.Add(Lines[i]);
            }
        }
        else
        {
            (_anchor, _caret) = (null, null);
        }

        foreach (var line in before.Keys)
            if (line.Selection is null) _dirty.Add(line);
    }

    private void RedrawSelection()
    {
        MarkSelection();
        foreach (var line in _dirty) line.Refresh();
        _dirty.Clear();
    }

    private readonly AnsiParser _parser = new();
    private readonly HashSet<ConsoleLine> _dirty = [];
    private ConsoleLine? _current;
    private ConsoleLine? _cursorLine;
    private int _column;
    private int _up;   // normal screen: how many lines above the last one the cursor is (progress output moves up to redraw)
    private bool _cursorVisible;

    // full-screen mode
    private bool _alt;
    private int _row, _top, _bottom, _savedRow, _savedColumn;
    private bool _appHidden;
    private List<ConsoleLine> _normalLines = [];
    private ConsoleLine? _normalCurrent;
    private int _normalColumn;

    public ObservableCollection<ConsoleLine> Lines { get; } = [];

    /// <summary>Most lines kept; the oldest are dropped.</summary>
    public int MaxLines { get; set; } = 10_000;

    /// <summary>A line longer than this wraps onto the next one, so one endless line cannot swamp the view.</summary>
    public int MaxColumns { get; set; } = 4096;

    /// <summary>Size of the full-screen grid; set by <see cref="Resize"/>.</summary>
    public int ScreenColumns { get; private set; } = 120;

    public int ScreenRows { get; private set; } = 30;

    /// <summary>True while the device has the alternate (full-screen) screen on.</summary>
    public bool IsFullScreen => _alt;

    /// <summary>The device asked for "application cursor keys": arrows, Home and End must be sent in their ESC O forms.</summary>
    public bool ApplicationCursorKeys { get; private set; }

    /// <summary>Index in <see cref="Lines"/> of the line the cursor is on.</summary>
    public int CursorRow => _alt ? _row : Math.Max(0, Lines.Count - 1 - _up);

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

    /// <summary>Sets the grid size (what the view can show). In full-screen mode the grid is reshaped at once.</summary>
    public void Resize(int columns, int rows)
    {
        ScreenColumns = Math.Clamp(columns, 2, 1000);
        ScreenRows = Math.Clamp(rows, 2, 500);
        if (!_alt) return;

        var excess = Lines.Count - ScreenRows;
        if (excess > 0)
        {
            var fromTop = Math.Min(excess, Math.Max(0, _row - (ScreenRows - 1)));
            for (var i = 0; i < fromTop; i++) Lines.RemoveAt(0);
            for (var i = 0; i < excess - fromTop; i++) Lines.RemoveAt(Lines.Count - 1);
            _row -= fromTop;
        }

        while (Lines.Count < ScreenRows) Lines.Add(NewGridLine());
        _row = Math.Clamp(_row, 0, ScreenRows - 1);
        _column = Math.Min(_column, ScreenColumns);
        _top = 0;
        _bottom = ScreenRows - 1;
        foreach (var line in Lines) _dirty.Add(line);
        ShowCursor();
    }

    public void Append(RowDirection direction, string text)
    {
        switch (direction)
        {
            case RowDirection.Tx:
                return;
            case RowDirection.Info:
                LeaveFullScreen();
                ApplicationCursorKeys = false;
                _appHidden = false;
                _current = null;
                _column = 0;
                _up = 0;
                var info = new ConsoleLine(isInfo: true);
                Lines.Add(info);
                foreach (var c in text) info.Write(info.Length, c, AnsiStyle.Default);
                _dirty.Add(info);
                break;
            default:
                foreach (var token in _parser.Tokenize(text)) Apply(token);
                break;
        }

        if (!_alt)
            while (Lines.Count > Math.Max(1, MaxLines)) Lines.RemoveAt(0);
        ShowCursor();
    }

    public void Clear()
    {
        _alt = false;
        _normalLines = [];
        ApplicationCursorKeys = false;
        _appHidden = false;
        _current = null;
        _cursorLine = null;
        _column = 0;
        _up = 0;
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
            case AnsiEscape esc:
                Escape(esc.Final);
                break;
        }
    }

    private void Put(char c, AnsiStyle style)
    {
        if (_alt)
        {
            if (_column >= ScreenColumns)
            {
                _column = 0;
                LineFeed();
            }

            Lines[_row].Write(_column++, c, style);
            _dirty.Add(Lines[_row]);
            return;
        }

        if (_column >= MaxColumns) NewLine();
        Line().Write(_column++, c, style);
        _dirty.Add(_current!);
    }

    private void Control(char c)
    {
        if (_alt)
        {
            _column = Math.Min(_column, ScreenColumns - 1);
            switch (c)
            {
                case '\r': _column = 0; break;
                case '\n' or '\v' or '\f': LineFeed(); break;
                case '\b': _column = Math.Max(0, _column - 1); break;
                case '\t': _column = Math.Min(ScreenColumns - 1, (_column / 8 + 1) * 8); break;
            }

            return;
        }

        switch (c)
        {
            case '\r': _column = 0; break;
            case '\n':
                if (_up > 0) { MoveVertically(1); _column = 0; }
                else NewLine();
                break;
            case '\b': _column = Math.Max(0, _column - 1); break;
            case '\t': _column = Math.Min(MaxColumns, (_column / 8 + 1) * 8); break;
        }
    }

    private void Escape(char final)
    {
        if (!_alt) return;
        switch (final)
        {
            case '7': _savedRow = _row; _savedColumn = _column; break;
            case '8': _row = Math.Clamp(_savedRow, 0, ScreenRows - 1); _column = Math.Min(_savedColumn, ScreenColumns); break;
            case 'D': LineFeed(); break;
            case 'E': _column = 0; LineFeed(); break;
            case 'M': ReverseIndex(); break;
        }
    }

    private void Csi(AnsiCsi csi)
    {
        var args = csi.Args;
        int Arg(int index, int fallback = 1) => index < args.Count && args[index] > 0 ? args[index] : fallback;

        // modes that matter in both screens
        if (csi.Final is 'h' or 'l')
        {
            foreach (var mode in args) SetMode(mode, csi.Final == 'h');
            return;
        }

        if (_alt)
        {
            FullScreenCsi(csi, Arg);
            return;
        }

        var n = args.Count > 0 ? args[0] : 0;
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
            case 'A': MoveVertically(-count); break;
            case 'B': MoveVertically(count); break;
            case 'E': MoveVertically(count); _column = 0; break;
            case 'F': MoveVertically(-count); _column = 0; break;
            case 'C': _column = Math.Min(MaxColumns, _column + count); break;
            case 'D': _column = Math.Max(0, _column - count); break;
            case 'G': _column = Math.Clamp(count - 1, 0, MaxColumns); break;
            case 'P': Line().DeleteChars(_column, count); _dirty.Add(_current!); break;
            case '@': Line().InsertBlanks(_column, count); _dirty.Add(_current!); break;
            case 'J' when n == 0:
                Line().EraseToEnd(_column);
                _dirty.Add(_current!);
                for (; _up > 0; _up--)
                {
                    _dirty.Remove(Lines[^1]);
                    Lines.RemoveAt(Lines.Count - 1);
                }

                break;
            case 'J' when n is 2 or 3:
                _up = 0;
                Lines.Clear();
                _dirty.Clear();
                _current = null;
                _cursorLine = null;
                _column = 0;
                break;
        }
    }

    /// <summary>Moves the cursor between the lines already there, staying within the last screenful as a terminal does.</summary>
    private void MoveVertically(int delta)
    {
        Line();
        _up = Math.Clamp(_up - delta, 0, Math.Min(Lines.Count, ScreenRows) - 1);
        _current = Lines[Lines.Count - 1 - _up];
    }

    private void FullScreenCsi(AnsiCsi csi, Func<int, int, int> arg)
    {
        var n = arg(0, 1);
        var mode = csi.Args.Count > 0 ? csi.Args[0] : 0;
        _column = Math.Min(_column, ScreenColumns - 1);
        var line = Lines[_row];

        switch (csi.Final)
        {
            case 'H' or 'f':
                MoveTo(arg(0, 1) - 1, arg(1, 1) - 1);
                break;
            case 'A': _row = Math.Max(_row >= _top ? _top : 0, _row - n); break;
            case 'B' or 'e': _row = Math.Min(_row <= _bottom ? _bottom : ScreenRows - 1, _row + n); break;
            case 'C' or 'a': _column = Math.Min(ScreenColumns - 1, _column + n); break;
            case 'D': _column = Math.Max(0, _column - n); break;
            case 'E': _row = Math.Min(_row <= _bottom ? _bottom : ScreenRows - 1, _row + n); _column = 0; break;
            case 'F': _row = Math.Max(_row >= _top ? _top : 0, _row - n); _column = 0; break;
            case 'G' or '`': _column = Math.Clamp(n - 1, 0, ScreenColumns - 1); break;
            case 'd': _row = Math.Clamp(n - 1, 0, ScreenRows - 1); break;
            case 'K':
                if (mode == 0) line.EraseToEnd(_column);
                else if (mode == 1) line.EraseToStart(_column);
                else if (mode == 2) line.EraseAll();
                _dirty.Add(line);
                break;
            case 'J':
                if (mode is 0)
                {
                    line.EraseToEnd(_column);
                    for (var i = _row + 1; i < Lines.Count; i++) { Lines[i].EraseAll(); _dirty.Add(Lines[i]); }
                }
                else if (mode is 1)
                {
                    for (var i = 0; i < _row; i++) { Lines[i].EraseAll(); _dirty.Add(Lines[i]); }
                    line.EraseToStart(_column);
                }
                else
                {
                    foreach (var l in Lines) { l.EraseAll(); _dirty.Add(l); }
                }

                _dirty.Add(line);
                break;
            case 'X':
                for (var i = 0; i < n && _column + i < line.Length; i++) line.Write(_column + i, ' ', AnsiStyle.Default);
                _dirty.Add(line);
                break;
            case 'P': line.DeleteChars(_column, n); _dirty.Add(line); break;
            case '@':
                line.InsertBlanks(_column, n);
                if (line.Length > ScreenColumns) line.EraseToEnd(ScreenColumns);
                _dirty.Add(line);
                break;
            case 'L' when _row >= _top && _row <= _bottom: InsertLines(n); break;
            case 'M' when _row >= _top && _row <= _bottom: DeleteLines(n); break;
            case 'S': for (var i = 0; i < n; i++) ScrollUp(); break;
            case 'T': for (var i = 0; i < n; i++) ScrollDown(); break;
            case 'r':
                var top = arg(0, 1) - 1;
                var bottom = arg(1, ScreenRows) - 1;
                if (top < bottom && bottom < ScreenRows) { _top = top; _bottom = bottom; }
                else { _top = 0; _bottom = ScreenRows - 1; }
                MoveTo(0, 0);
                break;
            case 's' when csi.Args.Count == 0: Escape('7'); break;
            case 'u' when csi.Args.Count == 0: Escape('8'); break;
        }
    }

    private void SetMode(int mode, bool on)
    {
        switch (mode)
        {
            case 1: ApplicationCursorKeys = on; break;
            case 25: _appHidden = !on; break;
            case 47 or 1047 or 1049:
                if (on) EnterFullScreen();
                else LeaveFullScreen();
                break;
        }
    }

    private ConsoleLine NewGridLine() => new(noWrap: true);

    private void EnterFullScreen()
    {
        if (_alt) return;
        _normalLines = [.. Lines];
        _normalCurrent = _current;
        _normalColumn = _column;
        foreach (var line in _normalLines) line.CursorColumn = null;

        Lines.Clear();
        _dirty.Clear();
        for (var i = 0; i < ScreenRows; i++) Lines.Add(NewGridLine());
        foreach (var line in Lines) _dirty.Add(line);
        _alt = true;
        _row = 0;
        _column = 0;
        _top = 0;
        _bottom = ScreenRows - 1;
        _cursorLine = null;
        _current = Lines[0];
    }

    private void LeaveFullScreen()
    {
        if (!_alt) return;
        _alt = false;
        _dirty.Clear();
        Lines.Clear();
        foreach (var line in _normalLines) Lines.Add(line);
        _current = _normalCurrent;
        _column = _normalColumn;
        _cursorLine = null;
        _normalLines = [];
        if (_current is not null) _dirty.Add(_current);
    }

    private void MoveTo(int row, int column)
    {
        _row = Math.Clamp(row, 0, ScreenRows - 1);
        _column = Math.Clamp(column, 0, ScreenColumns - 1);
    }

    private void LineFeed()
    {
        if (_row == _bottom) ScrollUp();
        else if (_row < ScreenRows - 1) _row++;
    }

    private void ReverseIndex()
    {
        if (_row == _top) ScrollDown();
        else if (_row > 0) _row--;
    }

    private void ScrollUp()
    {
        Lines.RemoveAt(_top);
        var fresh = NewGridLine();
        Lines.Insert(_bottom, fresh);
        _dirty.Add(fresh);
    }

    private void ScrollDown()
    {
        Lines.RemoveAt(_bottom);
        var fresh = NewGridLine();
        Lines.Insert(_top, fresh);
        _dirty.Add(fresh);
    }

    private void InsertLines(int count)
    {
        for (var i = 0; i < Math.Min(count, _bottom - _row + 1); i++)
        {
            Lines.RemoveAt(_bottom);
            var fresh = NewGridLine();
            Lines.Insert(_row, fresh);
            _dirty.Add(fresh);
        }
    }

    private void DeleteLines(int count)
    {
        for (var i = 0; i < Math.Min(count, _bottom - _row + 1); i++)
        {
            Lines.RemoveAt(_row);
            var fresh = NewGridLine();
            Lines.Insert(_bottom, fresh);
            _dirty.Add(fresh);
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
        _up = 0;
        Lines.Add(_current);
        _dirty.Add(_current);
    }

    /// <summary>Moves the cursor mark to where it is now and redraws every line that changed.</summary>
    private void ShowCursor()
    {
        if (_alt) _current = Lines[_row];

        if (_cursorLine is not null)
        {
            _cursorLine.CursorColumn = null;
            _dirty.Add(_cursorLine);
        }

        var shown = _cursorVisible && !_appHidden && _current is not null;
        _cursorLine = shown ? _current : null;
        if (shown) _current!.CursorColumn = _alt ? Math.Min(_column, ScreenColumns - 1) : _column;
        if (_current is not null) _dirty.Add(_current);
        if (_anchor is not null) MarkSelection();

        foreach (var line in _dirty) line.Refresh();
        _dirty.Clear();
    }
}
