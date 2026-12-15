using CatToolBox.Core.Terminals;

namespace CatToolBox.Core.Tests.Terminals;

public sealed class AnsiParserTests
{
    [Fact]
    public void Colour_then_reset_gives_two_runs()
    {
        var runs = new AnsiParser().Feed("\e[31mred\e[0m plain");
        Assert.Equal(2, runs.Count);
        Assert.Equal("red", runs[0].Text);
        Assert.Equal(1, runs[0].Style.Foreground);
        Assert.Equal(" plain", runs[1].Text);
        Assert.Equal(new AnsiStyle(null, null, false), runs[1].Style);
    }

    [Fact]
    public void Bold_and_green()
    {
        var run = Assert.Single(new AnsiParser().Feed("\e[1;32mok"));
        Assert.True(run.Style.Bold);
        Assert.Equal(2, run.Style.Foreground);
    }

    [Fact]
    public void Bright_foreground_and_background_use_indexes_8_to_15_and_0_to_7()
    {
        var run = Assert.Single(new AnsiParser().Feed("\e[91;44mx"));
        Assert.Equal(9, run.Style.Foreground);
        Assert.Equal(4, run.Style.Background);
    }

    [Fact]
    public void Escape_sequence_cut_between_feeds_still_applies()
    {
        var parser = new AnsiParser();
        Assert.Empty(parser.Feed("\e[3"));
        var run = Assert.Single(parser.Feed("1mX"));
        Assert.Equal("X", run.Text);
        Assert.Equal(1, run.Style.Foreground);
    }

    [Fact]
    public void Style_carries_over_to_the_next_feed()
    {
        var parser = new AnsiParser();
        parser.Feed("\e[32mone");
        var run = Assert.Single(parser.Feed("two"));
        Assert.Equal(2, run.Style.Foreground);
    }

    [Fact]
    public void Clear_screen_and_cursor_moves_are_swallowed()
    {
        var run = Assert.Single(new AnsiParser().Feed("\e[2J\e[Hhi"));
        Assert.Equal("hi", run.Text);
    }

    [Fact]
    public void Lone_escape_at_the_end_does_not_throw()
    {
        var parser = new AnsiParser();
        Assert.Equal("a", Assert.Single(parser.Feed("a\e")).Text);
        Assert.Empty(parser.Feed(""));
    }

    [Fact]
    public void Tokenize_separates_text_control_characters_and_non_colour_sequences()
    {
        var tokens = new AnsiParser().Tokenize("ab\r\ncd\e[K\e[2D\e[31mX");

        Assert.Collection(tokens,
            t => Assert.Equal(new AnsiText("ab", AnsiStyle.Default), t),
            t => Assert.Equal(new AnsiControl('\r'), t),
            t => Assert.Equal(new AnsiControl('\n'), t),
            t => Assert.Equal(new AnsiText("cd", AnsiStyle.Default), t),
            t => { var c = Assert.IsType<AnsiCsi>(t); Assert.Equal('K', c.Final); Assert.Empty(c.Args); },
            t => { var c = Assert.IsType<AnsiCsi>(t); Assert.Equal('D', c.Final); Assert.Equal(new[] { 2 }, c.Args); },
            t => Assert.Equal(new AnsiText("X", new AnsiStyle(1, null, false)), t));
    }

    [Fact]
    public void Tokenize_swallows_charset_selection_and_window_title_sequences()
    {
        var tokens = new AnsiParser().Tokenize("\e(Bhi\e]0;title\ax");
        Assert.Equal("hix", Assert.Single(tokens.OfType<AnsiText>()).Text);
    }

    [Fact]
    public void Tokenize_keeps_a_cut_sequence_for_the_next_call()
    {
        var parser = new AnsiParser();
        Assert.Empty(parser.Tokenize("\e[1"));
        var csi = Assert.IsType<AnsiCsi>(Assert.Single(parser.Tokenize("0C")));
        Assert.Equal('C', csi.Final);
        Assert.Equal(new[] { 10 }, csi.Args);
    }

    [Fact]
    public void Feed_still_keeps_control_characters_as_text()
    {
        var run = Assert.Single(new AnsiParser().Feed("a\tb"));
        Assert.Equal("a\tb", run.Text);
    }

    [Fact]
    public void Reverse_video_is_part_of_the_style()
    {
        var texts = new AnsiParser().Tokenize("\e[7mhi\e[27mx").OfType<AnsiText>().ToArray();
        Assert.True(texts[0].Style.Reverse);
        Assert.False(texts[1].Style.Reverse);
    }

    [Fact]
    public void Tokenize_reports_save_restore_and_reverse_index_escapes()
    {
        var tokens = new AnsiParser().Tokenize("\e7a\e8\eM");
        Assert.Equal(new[] { '7', '8', 'M' }, tokens.OfType<AnsiEscape>().Select(t => t.Final));
        Assert.Equal("a", Assert.Single(tokens.OfType<AnsiText>()).Text);
    }

    [Fact]
    public void Line_drawing_charset_turns_letters_into_box_characters_until_switched_back()
    {
        var text = new AnsiParser().Tokenize("\e(0lqqk\e(B lqk").OfType<AnsiText>().Select(t => t.Text);
        Assert.Equal("┌──┐ lqk", string.Concat(text));
    }
}
