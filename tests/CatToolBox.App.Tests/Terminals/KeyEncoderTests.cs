using System.Windows.Input;
using CatToolBox.App.Terminals;
using CatToolBox.Core.Terminals;

namespace CatToolBox.App.Tests.Terminals;

public sealed class KeyEncoderTests
{
    private static byte[]? Encode(Key key, ModifierKeys mods = ModifierKeys.None, bool ssh = false, NewLineMode nl = NewLineMode.CrLf) =>
        KeyEncoder.Encode(key, mods, ssh, nl);

    private static byte[] Esc(string rest) => [0x1B, .. System.Text.Encoding.ASCII.GetBytes(rest)];

    [Fact]
    public void Enter_over_ssh_is_a_carriage_return() => Assert.Equal(new byte[] { 13 }, Encode(Key.Enter, ssh: true));

    [Theory]
    [InlineData(NewLineMode.CrLf, new byte[] { 13, 10 })]
    [InlineData(NewLineMode.Lf, new byte[] { 10 })]
    [InlineData(NewLineMode.Cr, new byte[] { 13 })]
    [InlineData(NewLineMode.None, new byte[0])]
    public void Enter_elsewhere_follows_the_line_ending_setting(NewLineMode mode, byte[] expected) =>
        Assert.Equal(expected, Encode(Key.Enter, nl: mode));

    [Fact]
    public void Editing_keys()
    {
        Assert.Equal(new byte[] { 0x7F }, Encode(Key.Back));
        Assert.Equal(new byte[] { 9 }, Encode(Key.Tab));
        Assert.Equal(new byte[] { 0x1B }, Encode(Key.Escape));
        Assert.Equal(Esc("[3~"), Encode(Key.Delete));
        Assert.Equal(Esc("[2~"), Encode(Key.Insert));
    }

    [Fact]
    public void Cursor_and_page_keys()
    {
        Assert.Equal(Esc("[A"), Encode(Key.Up));
        Assert.Equal(Esc("[B"), Encode(Key.Down));
        Assert.Equal(Esc("[C"), Encode(Key.Right));
        Assert.Equal(Esc("[D"), Encode(Key.Left));
        Assert.Equal(Esc("[H"), Encode(Key.Home));
        Assert.Equal(Esc("[F"), Encode(Key.End));
        Assert.Equal(Esc("[5~"), Encode(Key.PageUp));
        Assert.Equal(Esc("[6~"), Encode(Key.PageDown));
    }

    [Fact]
    public void Function_keys()
    {
        Assert.Equal(Esc("OP"), Encode(Key.F1));
        Assert.Equal(Esc("[15~"), Encode(Key.F5));
        Assert.Equal(Esc("[24~"), Encode(Key.F12));
    }

    [Theory]
    [InlineData(Key.C, 3)]
    [InlineData(Key.D, 4)]
    [InlineData(Key.Z, 26)]
    [InlineData(Key.A, 1)]
    public void Control_letters_send_control_characters(Key key, byte expected) =>
        Assert.Equal(new[] { expected }, Encode(key, ModifierKeys.Control));

    [Fact]
    public void Keys_that_arrive_as_text_are_left_to_the_text_input()
    {
        Assert.Null(Encode(Key.A));
        Assert.Null(Encode(Key.D1));
        Assert.Null(Encode(Key.Space));
        Assert.Null(Encode(Key.A, ModifierKeys.Shift));
    }

    [Fact]
    public void Ctrl_shift_and_alt_combinations_are_not_sent()
    {
        Assert.Null(Encode(Key.C, ModifierKeys.Control | ModifierKeys.Shift)); // copy, handled by the page
        Assert.Null(Encode(Key.V, ModifierKeys.Control | ModifierKeys.Shift)); // paste
        Assert.Null(Encode(Key.X, ModifierKeys.Alt));
    }
}
