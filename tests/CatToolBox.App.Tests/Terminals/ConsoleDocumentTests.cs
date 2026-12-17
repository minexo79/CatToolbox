using CatToolBox.App.Terminals;
using CatToolBox.Core.Terminals;

namespace CatToolBox.App.Tests.Terminals;

public sealed class ConsoleDocumentTests
{
    private readonly ConsoleDocument _sut = new();

    private string[] Texts() => _sut.Lines.Select(l => l.Text).ToArray();

    private void Rx(string text) => _sut.Append(RowDirection.Rx, text);

    private ConsolePoint At(int line, int column) => new(_sut.Lines[line], column);

    [Fact]
    public void Selecting_inside_a_line_gives_that_part()
    {
        Rx("hello world");
        _sut.Select(At(0, 6), At(0, 11));
        Assert.True(_sut.HasSelection);
        Assert.Equal("world", _sut.SelectedText());
    }

    [Fact]
    public void Selecting_across_lines_works_in_either_direction()
    {
        Rx("first\nsecond\nthird");
        _sut.Select(At(2, 2), At(0, 3));
        Assert.Equal(string.Join(Environment.NewLine, "st", "second", "th"), _sut.SelectedText());
    }

    [Fact]
    public void Blanks_at_the_end_of_a_copied_line_are_dropped()
    {
        Rx("a   \nb");
        _sut.SelectAll();
        Assert.Equal(string.Join(Environment.NewLine, "a", "b"), _sut.SelectedText());
    }

    [Fact]
    public void An_empty_range_is_not_a_selection()
    {
        Rx("abc");
        _sut.Select(At(0, 1), At(0, 1));
        Assert.False(_sut.HasSelection);
    }

    [Fact]
    public void Selected_characters_are_drawn_highlighted_until_the_selection_is_cleared()
    {
        Rx("abcdef");
        _sut.Select(At(0, 2), At(0, 4));
        var selected = Assert.Single(_sut.Lines[0].Runs, r => r.Style == ConsoleDocument.SelectionStyle);
        Assert.Equal("cd", selected.Text);

        _sut.ClearSelection();
        Assert.DoesNotContain(_sut.Lines[0].Runs, r => r.Style == ConsoleDocument.SelectionStyle);
    }

    [Fact]
    public void Output_that_arrives_keeps_the_selection()
    {
        Rx("abc\n");
        _sut.Select(At(0, 0), At(0, 3));
        Rx("more output\n");
        Assert.Equal("abc", _sut.SelectedText());
    }

    [Fact]
    public void A_selection_whose_line_is_gone_is_dropped()
    {
        Rx("abc");
        _sut.Select(At(0, 0), At(0, 3));
        _sut.Clear();
        Assert.False(_sut.HasSelection);
        Assert.Equal("", _sut.SelectedText());
    }

    [Fact]
    public void A_word_can_be_selected_from_any_character_in_it()
    {
        Rx("ls /etc/hosts now");
        _sut.SelectWord(At(0, 6));
        Assert.Equal("/etc/hosts", _sut.SelectedText());
    }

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

    // ---- progress output that redraws several lines (docker pull, docker compose up) ----

    [Fact]
    public void Cursor_up_redraws_the_earlier_lines_in_place()
    {
        Rx("$ docker compose pull\r\npostgres 6.5s\r\nrunner 6.5s\r\n");
        Rx("\e[2A\e[2Kpostgres 6.6s\r\n\e[2Krunner 6.6s\r\n");
        Rx("\e[2A\e[2Kpostgres 6.7s\r\n\e[2Krunner 6.7s\r\n");
        Assert.Equal(new[] { "$ docker compose pull", "postgres 6.7s", "runner 6.7s", "" }, Texts());
    }

    [Fact]
    public void Cursor_down_returns_to_the_later_lines_and_stops_at_the_last_one()
    {
        Rx("a\r\nb\r\nc");
        Rx("\e[2A\rA\e[9B\rC");
        Assert.Equal(new[] { "A", "b", "C" }, Texts());
    }

    [Fact]
    public void Previous_and_next_line_also_return_to_the_first_column()
    {
        Rx("aa\r\nbb\r\ncc");
        Rx("\e[2FX\e[EY");
        Assert.Equal(new[] { "Xa", "Yb", "cc" }, Texts());
    }

    [Fact]
    public void Cursor_up_stops_at_the_top_of_the_visible_screen()
    {
        _sut.Resize(20, 3);
        Rx("1\r\n2\r\n3\r\n4\r\n5");
        Rx("\e[99A\rX");
        Assert.Equal(new[] { "1", "2", "X", "4", "5" }, Texts());
    }

    [Fact]
    public void Erase_below_drops_the_lines_under_the_cursor()
    {
        Rx("a\r\nbcd\r\ne\r\nf");
        Rx("\e[2A\e[J");
        Assert.Equal(new[] { "a", "b" }, Texts());
    }

    [Fact]
    public void The_cursor_is_drawn_on_the_line_it_moved_up_to()
    {
        _sut.CursorVisible = true;
        Rx("a\r\nb\r\nc\e[2A");
        Assert.NotNull(_sut.Lines[0].CursorColumn);
        Assert.Equal(0, _sut.CursorRow);
    }

    [Fact]
    public void An_info_message_after_moving_up_goes_below_everything()
    {
        Rx("a\r\nb\e[A");
        _sut.Append(RowDirection.Info, "lost");
        Rx("c\r\nd");
        Assert.Equal(new[] { "a", "b", "lost", "c", "d" }, Texts());
    }

    // ---- full-screen mode (programs such as raspi-config, htop, vim) ----

    private void Enter(int columns = 10, int rows = 4)
    {
        _sut.Resize(columns, rows);
        Rx("\e[?1049h");
    }

    [Fact]
    public void The_alternate_screen_is_a_blank_grid_and_leaving_it_restores_the_shell()
    {
        Rx("$ ls\n");
        Enter();

        Assert.True(_sut.IsFullScreen);
        Assert.Equal(new[] { "", "", "", "" }, Texts());

        Rx("\e[?1049l");

        Assert.False(_sut.IsFullScreen);
        Assert.Equal(new[] { "$ ls", "" }, Texts());
    }

    [Fact]
    public void Absolute_positions_write_at_the_given_row_and_column()
    {
        Enter();
        Rx("\e[2;3HAB");
        Assert.Equal("  AB", _sut.Lines[1].Text);
        Rx("\e[H\e[1;1HX");
        Assert.Equal("X", _sut.Lines[0].Text);
    }

    [Fact]
    public void Cursor_up_down_left_right_move_within_the_grid()
    {
        Enter();
        Rx("\e[3;1Hx\e[2Ay\e[1Bz\e[1D\e[1D\e[1Cw");
        Assert.Equal(" y", _sut.Lines[0].Text);
        Assert.Equal("  w", _sut.Lines[1].Text);
        Assert.Equal("x", _sut.Lines[2].Text);
    }

    [Fact]
    public void Erase_in_display_and_line()
    {
        Enter();
        Rx("\e[1;1Habcdef\e[1;4H\e[K");
        Assert.Equal("abc", _sut.Lines[0].Text);

        Rx("\e[2;1Hdef\e[2J");
        Assert.All(_sut.Lines, l => Assert.Equal("", l.Text));
        Assert.Equal(4, _sut.Lines.Count);
    }

    [Fact]
    public void Erase_characters_blanks_them_without_moving_the_rest()
    {
        Enter();
        Rx("\e[1;1Habcdef\e[1;2H\e[2X");
        Assert.Equal("a  def", _sut.Lines[0].Text);
    }

    [Fact]
    public void Text_wraps_at_the_last_column()
    {
        Enter(5, 3);
        Rx("abcdefg");
        Assert.Equal("abcde", _sut.Lines[0].Text);
        Assert.Equal("fg", _sut.Lines[1].Text);
    }

    [Fact]
    public void A_line_feed_on_the_bottom_row_scrolls_the_grid_up()
    {
        Enter(5, 3);
        Rx("1\r\n2\r\n3\r\n4");
        Assert.Equal(new[] { "2", "3", "4" }, Texts());
    }

    [Fact]
    public void A_scroll_region_leaves_the_rows_outside_it_alone()
    {
        Enter(5, 4);
        Rx("\e[1;1Htop\e[2;1Ha\e[3;1Hb\e[4;1Hbot\e[2;3r\e[3;1H\n");
        Assert.Equal(new[] { "top", "b", "", "bot" }, Texts());
    }

    [Fact]
    public void Insert_and_delete_lines()
    {
        Enter(5, 4);
        Rx("\e[1;1H1\e[2;1H2\e[3;1H3\e[4;1H4\e[2;1H\e[L");
        Assert.Equal(new[] { "1", "", "2", "3" }, Texts());
        Rx("\e[M");
        Assert.Equal(new[] { "1", "2", "3", "" }, Texts());
    }

    [Fact]
    public void Reverse_index_on_the_top_row_scrolls_down()
    {
        Enter(5, 3);
        Rx("a\e[1;1H\eM");
        Assert.Equal(new[] { "", "a", "" }, Texts());
    }

    [Fact]
    public void Save_and_restore_cursor()
    {
        Enter();
        Rx("\e[2;3H\e7\e[1;1H\e8X");
        Assert.Equal("  X", _sut.Lines[1].Text);
    }

    [Fact]
    public void Reverse_video_is_kept_in_the_style()
    {
        Rx("\e[7mx");
        Assert.True(_sut.Lines[0].Runs[0].Style.Reverse);
    }

    [Fact]
    public void The_application_can_hide_and_show_the_cursor()
    {
        _sut.CursorVisible = true;
        Rx("\e[?25l");
        Assert.DoesNotContain(_sut.Lines, l => l.CursorColumn is not null);
        Rx("\e[?25h");
        Assert.Contains(_sut.Lines, l => l.CursorColumn is not null);
    }

    [Fact]
    public void Application_cursor_key_mode_is_tracked()
    {
        Assert.False(_sut.ApplicationCursorKeys);
        Rx("\e[?1h");
        Assert.True(_sut.ApplicationCursorKeys);
        Rx("\e[?1l");
        Assert.False(_sut.ApplicationCursorKeys);
    }

    [Fact]
    public void An_info_message_leaves_the_alternate_screen_first()
    {
        Rx("$ ");
        Enter();
        _sut.Append(RowDirection.Info, "connection lost");
        Assert.False(_sut.IsFullScreen);
        Assert.Equal("connection lost", _sut.Lines[^1].Text);
    }

    [Fact]
    public void Resizing_in_full_screen_reshapes_the_grid()
    {
        Enter(10, 4);
        Rx("\e[1;1Ha");
        _sut.Resize(10, 6);
        Assert.Equal(6, _sut.Lines.Count);
        Assert.Equal("a", _sut.Lines[0].Text);
        _sut.Resize(10, 2);
        Assert.Equal(2, _sut.Lines.Count);
    }
}
