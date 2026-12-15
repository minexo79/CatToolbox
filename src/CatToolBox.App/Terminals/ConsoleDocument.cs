using System.Collections.ObjectModel;
using CommunityToolkit.Mvvm.ComponentModel;
using CatToolBox.Core.Terminals;

namespace CatToolBox.App.Terminals;

/// <summary>One line of the console: styled runs. The last line may still be growing (a prompt, or a half-received line).</summary>
public sealed class ConsoleLine : ObservableObject
{
    private IReadOnlyList<AnsiRun> _runs = [];

    public ConsoleLine(bool isInfo = false) => IsInfo = isInfo;

    /// <summary>A message from the app (a connection error), not data from the device.</summary>
    public bool IsInfo { get; }

    /// <summary>Replaced, never edited in place, so a binding sees every change.</summary>
    public IReadOnlyList<AnsiRun> Runs
    {
        get => _runs;
        private set => SetProperty(ref _runs, value);
    }

    internal void Add(IReadOnlyList<AnsiRun> more) => Runs = [.. _runs, .. more];
}

/// <summary>
/// The text of the console, built from what the device sends: ANSI colours become styled runs, other escape codes are dropped,
/// and a line without its line ending stays open so the next data continues it. What the user sent is not echoed here;
/// an SSH shell echoes by itself.
/// </summary>
public sealed class ConsoleDocument
{
    private readonly AnsiParser _parser = new();
    private ConsoleLine? _open;

    public ObservableCollection<ConsoleLine> Lines { get; } = [];

    /// <summary>Most lines kept; the oldest are dropped.</summary>
    public int MaxLines { get; set; } = 10_000;

    public void Append(RowDirection direction, string text)
    {
        switch (direction)
        {
            case RowDirection.Tx:
                return;
            case RowDirection.Info:
                _open = null;
                var info = new ConsoleLine(isInfo: true);
                info.Add([new AnsiRun(text, AnsiStyle.Default)]);
                Lines.Add(info);
                break;
            default:
                AppendData(text);
                break;
        }

        while (Lines.Count > Math.Max(1, MaxLines)) Lines.RemoveAt(0);
    }

    public void Clear()
    {
        _open = null;
        Lines.Clear();
    }

    private void AppendData(string text)
    {
        var parts = text.Split('\n');
        for (var i = 0; i < parts.Length; i++)
        {
            var last = i == parts.Length - 1;
            var runs = _parser.Feed(parts[i].Replace("\r", ""));
            if (runs.Count > 0 || !last)
            {
                if (_open is null)
                {
                    _open = new ConsoleLine();
                    Lines.Add(_open);
                }

                _open.Add(runs);
            }

            if (!last) _open = null;
        }
    }
}
