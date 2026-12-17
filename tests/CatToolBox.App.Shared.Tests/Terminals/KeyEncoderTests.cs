using CatToolBox.App.Terminals;
using CatToolBox.Core.Terminals;

namespace CatToolBox.App.Tests.Terminals;

public sealed class KeyEncoderTests
{
    private static byte[]? Encode(TerminalKey key, TerminalModifiers mods = TerminalModifiers.None, bool ssh = false, NewLineMode nl = NewLineMode.CrLf, bool appCursor = false) =>
        KeyEncoder.Encode(key, mods, ssh, nl, appCursor);

    private static byte[] Esc(string rest) => [0x1B, .. System.Text.Encoding.ASCII.GetBytes(rest)];

    [Fact]
    public void Enter_over_ssh_is_a_carriage_return() => Assert.Equal(new byte[] { 13 }, Encode(TerminalKey.Enter, ssh: true));

    [Theory]
    [InlineData(NewLineMode.CrLf, new byte[] { 13, 10 })]
    [InlineData(NewLineMode.Lf, new byte[] { 10 })]
    [InlineData(NewLineMode.Cr, new byte[] { 13 })]
    [InlineData(NewLineMode.None, new byte[0])]
    public void Enter_elsewhere_follows_the_line_ending_setting(NewLineMode mode, byte[] expected) =>
        Assert.Equal(expected, Encode(TerminalKey.Enter, nl: mode));

    [Fact]
    public void Editing_keys()
    {
        Assert.Equal(new byte[] { 0x7F }, Encode(TerminalKey.Back));
        Assert.Equal(new byte[] { 9 }, Encode(TerminalKey.Tab));
        Assert.Equal(new byte[] { 0x1B }, Encode(TerminalKey.Escape));
        Assert.Equal(Esc("[3~"), Encode(TerminalKey.Delete));
        Assert.Equal(Esc("[2~"), Encode(TerminalKey.Insert));
    }

    [Fact]
    public void Cursor_and_page_keys()
    {
        Assert.Equal(Esc("[A"), Encode(TerminalKey.Up));
        Assert.Equal(Esc("[B"), Encode(TerminalKey.Down));
        Assert.Equal(Esc("[C"), Encode(TerminalKey.Right));
        Assert.Equal(Esc("[D"), Encode(TerminalKey.Left));
        Assert.Equal(Esc("[H"), Encode(TerminalKey.Home));
        Assert.Equal(Esc("[F"), Encode(TerminalKey.End));
        Assert.Equal(Esc("[5~"), Encode(TerminalKey.PageUp));
        Assert.Equal(Esc("[6~"), Encode(TerminalKey.PageDown));
    }

    [Fact]
    public void Function_keys()
    {
        Assert.Equal(Esc("OP"), Encode(TerminalKey.F1));
        Assert.Equal(Esc("[15~"), Encode(TerminalKey.F5));
        Assert.Equal(Esc("[24~"), Encode(TerminalKey.F12));
    }

    [Theory]
    [InlineData(TerminalKey.C, 3)]
    [InlineData(TerminalKey.D, 4)]
    [InlineData(TerminalKey.Z, 26)]
    [InlineData(TerminalKey.A, 1)]
    public void Control_letters_send_control_characters(TerminalKey key, byte expected) =>
        Assert.Equal(new[] { expected }, Encode(key, TerminalModifiers.Control));

    [Fact]
    public void Keys_that_arrive_as_text_are_left_to_the_text_input()
    {
        Assert.Null(Encode(TerminalKey.A));
        Assert.Null(Encode(TerminalKey.D1));
        Assert.Null(Encode(TerminalKey.Space));
        Assert.Null(Encode(TerminalKey.A, TerminalModifiers.Shift));
    }

    [Fact]
    public void Ctrl_shift_and_alt_combinations_are_not_sent()
    {
        Assert.Null(Encode(TerminalKey.C, TerminalModifiers.Control | TerminalModifiers.Shift)); // copy, handled by the page
        Assert.Null(Encode(TerminalKey.V, TerminalModifiers.Control | TerminalModifiers.Shift)); // paste
        Assert.Null(Encode(TerminalKey.F4, TerminalModifiers.Alt));                          // closes the window
        Assert.Null(Encode(TerminalKey.A, TerminalModifiers.Control | TerminalModifiers.Alt));    // AltGr on many keyboards
    }

    [Fact]
    public void Application_cursor_mode_uses_the_SS3_forms()
    {
        Assert.Equal(Esc("OA"), Encode(TerminalKey.Up, appCursor: true));
        Assert.Equal(Esc("OB"), Encode(TerminalKey.Down, appCursor: true));
        Assert.Equal(Esc("OC"), Encode(TerminalKey.Right, appCursor: true));
        Assert.Equal(Esc("OD"), Encode(TerminalKey.Left, appCursor: true));
        Assert.Equal(Esc("OH"), Encode(TerminalKey.Home, appCursor: true));
        Assert.Equal(Esc("OF"), Encode(TerminalKey.End, appCursor: true));
        Assert.Equal(Esc("[5~"), Encode(TerminalKey.PageUp, appCursor: true));
    }

    [Fact]
    public void Modified_cursor_keys_carry_the_xterm_modifier_number()
    {
        Assert.Equal(Esc("[1;2A"), Encode(TerminalKey.Up, TerminalModifiers.Shift));
        Assert.Equal(Esc("[1;3D"), Encode(TerminalKey.Left, TerminalModifiers.Alt));
        Assert.Equal(Esc("[1;5C"), Encode(TerminalKey.Right, TerminalModifiers.Control, appCursor: true));
        Assert.Equal(Esc("[1;6H"), Encode(TerminalKey.Home, TerminalModifiers.Control | TerminalModifiers.Shift));
        Assert.Equal(Esc("[3;5~"), Encode(TerminalKey.Delete, TerminalModifiers.Control));
        Assert.Equal(Esc("[5;3~"), Encode(TerminalKey.PageUp, TerminalModifiers.Alt));
    }

    [Fact]
    public void Modified_function_keys()
    {
        Assert.Equal(Esc("[1;2P"), Encode(TerminalKey.F1, TerminalModifiers.Shift));
        Assert.Equal(Esc("[1;5S"), Encode(TerminalKey.F4, TerminalModifiers.Control));
        Assert.Equal(Esc("[15;2~"), Encode(TerminalKey.F5, TerminalModifiers.Shift));
        Assert.Equal(Esc("[24;5~"), Encode(TerminalKey.F12, TerminalModifiers.Control));
        Assert.Equal(Esc("[1;3Q"), Encode(TerminalKey.F2, TerminalModifiers.Alt));
    }

    [Fact]
    public void Alt_with_a_character_sends_escape_then_the_character()
    {
        Assert.Equal(Esc("b"), Encode(TerminalKey.B, TerminalModifiers.Alt));
        Assert.Equal(Esc("B"), Encode(TerminalKey.B, TerminalModifiers.Alt | TerminalModifiers.Shift));
        Assert.Equal(Esc("1"), Encode(TerminalKey.D1, TerminalModifiers.Alt));
        Assert.Equal(new byte[] { 0x1B, 0x7F }, Encode(TerminalKey.Back, TerminalModifiers.Alt));
        Assert.Equal(new byte[] { 0x1B, 13 }, Encode(TerminalKey.Enter, TerminalModifiers.Alt, ssh: true));
    }

    [Fact]
    public void Control_with_punctuation_sends_the_other_control_characters()
    {
        Assert.Equal(new byte[] { 0 }, Encode(TerminalKey.Space, TerminalModifiers.Control));
        Assert.Equal(new byte[] { 0x1B }, Encode(TerminalKey.OemOpenBrackets, TerminalModifiers.Control));
        Assert.Equal(new byte[] { 0x1C }, Encode(TerminalKey.OemBackslash, TerminalModifiers.Control));
        Assert.Equal(new byte[] { 0x1C }, Encode(TerminalKey.OemPipe, TerminalModifiers.Control));
        Assert.Equal(new byte[] { 0x1D }, Encode(TerminalKey.OemCloseBrackets, TerminalModifiers.Control));
    }

    [Fact]
    public void Shift_tab_and_control_backspace()
    {
        Assert.Equal(Esc("[Z"), Encode(TerminalKey.Tab, TerminalModifiers.Shift));
        Assert.Equal(new byte[] { 8 }, Encode(TerminalKey.Back, TerminalModifiers.Control));
    }
}
