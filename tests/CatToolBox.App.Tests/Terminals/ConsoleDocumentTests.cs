using CatToolBox.App.Terminals;
using CatToolBox.Core.Terminals;

namespace CatToolBox.App.Tests.Terminals;

public sealed class ConsoleDocumentTests
{
    private readonly ConsoleDocument _sut = new();

    private string[] Texts() => _sut.Lines.Select(l => string.Concat(l.Runs.Select(r => r.Text))).ToArray();

    [Fact]
    public void Colour_codes_become_styled_runs()
    {
        _sut.Append(RowDirection.Rx, "\e[31mred\e[0m x\n");

        var runs = Assert.Single(_sut.Lines).Runs;
        Assert.Equal(2, runs.Count);
        Assert.Equal(1, runs[0].Style.Foreground);
        Assert.Equal(" x", runs[1].Text);
        Assert.Null(runs[1].Style.Foreground);
    }

    [Fact]
    public void Lines_are_cut_at_line_feeds_and_blank_lines_are_kept()
    {
        _sut.Append(RowDirection.Rx, "a\n\nb\n");
        Assert.Equal(new[] { "a", "", "b" }, Texts());
    }

    [Fact]
    public void Carriage_returns_are_not_shown()
    {
        _sut.Append(RowDirection.Rx, "a\r\nb\r\n");
        Assert.Equal(new[] { "a", "b" }, Texts());
    }

    [Fact]
    public void An_unfinished_line_is_shown_and_continued_by_later_data()
    {
        _sut.Append(RowDirection.Rx, "pi@host:~$ ");
        Assert.Equal(new[] { "pi@host:~$ " }, Texts());

        _sut.Append(RowDirection.Rx, "ls\n");
        _sut.Append(RowDirection.Rx, "Documents\n");

        Assert.Equal(new[] { "pi@host:~$ ls", "Documents" }, Texts());
    }

    [Fact]
    public void An_escape_sequence_split_between_appends_still_applies()
    {
        _sut.Append(RowDirection.Rx, "\e[3");
        _sut.Append(RowDirection.Rx, "2mgreen\n");
        Assert.Equal((int?)2, _sut.Lines[0].Runs[0].Style.Foreground);
    }

    [Fact]
    public void The_oldest_lines_are_dropped_past_MaxLines()
    {
        var doc = new ConsoleDocument { MaxLines = 3 };
        doc.Append(RowDirection.Rx, "1\n2\n3\n4\n5\n");
        Assert.Equal(new[] { "3", "4", "5" }, doc.Lines.Select(l => l.Runs[0].Text));
    }

    [Fact]
    public void Sent_text_is_not_echoed_into_the_document()
    {
        _sut.Append(RowDirection.Tx, "ls\n");
        Assert.Empty(_sut.Lines);
    }

    [Fact]
    public void Info_text_is_its_own_flagged_line_after_an_unfinished_one()
    {
        _sut.Append(RowDirection.Rx, "pi$ ");
        _sut.Append(RowDirection.Info, "Device lost");

        Assert.Equal(new[] { "pi$ ", "Device lost" }, Texts());
        Assert.False(_sut.Lines[0].IsInfo);
        Assert.True(_sut.Lines[1].IsInfo);
    }

    [Fact]
    public void Clear_removes_everything()
    {
        _sut.Append(RowDirection.Rx, "a\nb");
        _sut.Clear();
        Assert.Empty(_sut.Lines);
        _sut.Append(RowDirection.Rx, "c\n");
        Assert.Equal(new[] { "c" }, Texts());
    }
}
