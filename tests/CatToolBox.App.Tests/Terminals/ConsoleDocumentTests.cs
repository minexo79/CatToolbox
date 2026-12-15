using CatToolBox.App.Terminals;
using CatToolBox.Core.Terminals;

namespace CatToolBox.App.Tests.Terminals;

public sealed class ConsoleDocumentTests
{
    private readonly ConsoleDocument _sut = new();

    private string[] Texts() => _sut.Lines.Select(l => l.Text).ToArray();

    private void Rx(string text) => _sut.Append(RowDirection.Rx, text);

    [Fact]
    public void Colour_codes_become_styled_runs()
    {
        Rx("\e[31mred\e[0m x\n");

        var runs = _sut.Lines[0].Runs;
        Assert.Equal(2, runs.Count);
        Assert.Equal((int?)1, runs[0].Style.Foreground);
        Assert.Equal(" x", runs[1].Text);
        Assert.Null(runs[1].Style.Foreground);
    }

    [Fact]
    public void Lines_are_cut_at_line_feeds_and_blank_lines_are_kept()
    {
        Rx("a\n\nb\n");
        Assert.Equal(new[] { "a", "", "b", "" }, Texts());
    }

    [Fact]
    public void Crlf_is_one_line_break()
    {
        Rx("a\r\nb\r\n");
        Assert.Equal(new[] { "a", "b", "" }, Texts());
    }

    [Fact]
    public void A_bare_line_feed_also_returns_to_the_first_column()
    {
        Rx("ab\ncd");
        Assert.Equal(new[] { "ab", "cd" }, Texts());
    }

    [Fact]
    public void Carriage_return_goes_back_to_the_start_and_overwrites()
    {
        Rx("abc\rX");
        Assert.Equal(new[] { "Xbc" }, Texts());
    }

    [Fact]
    public void Backspace_then_erase_to_end_removes_the_last_character_like_a_shell_does()
    {
        Rx("abc");
        Rx("\b\e[K");
        Assert.Equal(new[] { "ab" }, Texts());
    }

    [Fact]
    public void Cursor_left_and_delete_character_edit_in_the_middle()
    {
        Rx("abcd\e[2D\e[P");
        Assert.Equal(new[] { "abd" }, Texts());
    }

    [Fact]
    public void Cursor_right_and_typing_overwrites_in_place()
    {
        Rx("abcd\e[3D\e[1CX");
        Assert.Equal(new[] { "abXd" }, Texts());
    }

    [Fact]
    public void Erase_whole_line_and_erase_to_start()
    {
        Rx("abcdef\e[2K");
        Assert.Equal(new[] { "" }, Texts());

        _sut.Clear();
        Rx("abcdef\e[3D\e[1K");
        Assert.Equal(new[] { "    ef" }, Texts()); // erased up to and including the cursor cell
    }

    [Fact]
    public void Clear_screen_empties_the_document()
    {
        Rx("old\nlines\n\e[2Jnew");
        Assert.Equal(new[] { "new" }, Texts());
    }

    [Fact]
    public void Tab_moves_to_the_next_multiple_of_eight()
    {
        Rx("ab\tc");
        Assert.Equal(new[] { "ab      c" }, Texts());
    }

    [Fact]
    public void An_unfinished_line_is_shown_and_continued_by_later_data()
    {
        Rx("pi@host:~$ ");
        Assert.Equal(new[] { "pi@host:~$ " }, Texts());

        Rx("ls\r\nDocuments\r\n");

        Assert.Equal(new[] { "pi@host:~$ ls", "Documents", "" }, Texts());
    }

    [Fact]
    public void An_escape_sequence_split_between_appends_still_applies()
    {
        Rx("\e[3");
        Rx("2mgreen");
        Assert.Equal((int?)2, _sut.Lines[0].Runs[0].Style.Foreground);
        Assert.Equal("green", _sut.Lines[0].Text);
    }

    [Fact]
    public void Long_lines_wrap_at_MaxColumns()
    {
        var doc = new ConsoleDocument { MaxColumns = 5 };
        doc.Append(RowDirection.Rx, "abcdefgh\n");
        Assert.Equal(new[] { "abcde", "fgh", "" }, doc.Lines.Select(l => l.Text));
    }

    [Fact]
    public void The_oldest_lines_are_dropped_past_MaxLines()
    {
        var doc = new ConsoleDocument { MaxLines = 3 };
        doc.Append(RowDirection.Rx, "1\n2\n3\n4\n5\n");
        Assert.Equal(new[] { "4", "5", "" }, doc.Lines.Select(l => l.Text));
    }

    [Fact]
    public void Sent_text_is_not_echoed_into_the_document()
    {
        _sut.Append(RowDirection.Tx, "ls\n");
        Assert.Empty(_sut.Lines);
    }

    [Fact]
    public void Info_text_is_its_own_flagged_line_and_the_cursor_moves_below_it()
    {
        Rx("pi$ ");
        _sut.Append(RowDirection.Info, "Device lost");

        Assert.Equal(new[] { "pi$ ", "Device lost" }, Texts());
        Assert.False(_sut.Lines[0].IsInfo);
        Assert.True(_sut.Lines[1].IsInfo);

        Rx("again");
        Assert.Equal(new[] { "pi$ ", "Device lost", "again" }, Texts());
    }

    [Fact]
    public void The_cursor_is_drawn_on_its_line_only_while_visible()
    {
        Rx("ab");
        Assert.DoesNotContain(_sut.Lines[0].Runs, r => r.Style == ConsoleDocument.CursorStyle);

        _sut.CursorVisible = true;
        var cursor = Assert.Single(_sut.Lines[0].Runs, r => r.Style == ConsoleDocument.CursorStyle);
        Assert.Equal(" ", cursor.Text);          // sits after the last character
        Assert.Equal("ab", _sut.Lines[0].Text);  // Text never includes the cursor

        Rx("\e[D");
        cursor = Assert.Single(_sut.Lines[0].Runs, r => r.Style == ConsoleDocument.CursorStyle);
        Assert.Equal("b", cursor.Text);          // sits on the character it covers

        _sut.CursorVisible = false;
        Assert.DoesNotContain(_sut.Lines[0].Runs, r => r.Style == ConsoleDocument.CursorStyle);
    }

    [Fact]
    public void Clear_removes_everything()
    {
        Rx("a\nb");
        _sut.Clear();
        Assert.Empty(_sut.Lines);
        Rx("c\n");
        Assert.Equal(new[] { "c", "" }, Texts());
    }
}
