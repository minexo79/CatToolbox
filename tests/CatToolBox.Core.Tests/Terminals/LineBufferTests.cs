using System.Text;
using CatToolBox.Core.Terminals;

namespace CatToolBox.Core.Tests.Terminals;

public sealed class LineBufferTests
{
    private static byte[] B(string s) => Encoding.UTF8.GetBytes(s);

    [Fact]
    public void Splits_on_lf_crlf_and_cr()
    {
        var sut = new LineBuffer();
        var lines = sut.Append(B("a\nb\r\nc\rd"));
        Assert.Equal(new[] { "a", "b", "c" }, lines.Select(l => l.Text));
        Assert.Equal("d", sut.Pending);
    }

    [Fact]
    public void Crlf_split_across_packets_gives_one_line()
    {
        var sut = new LineBuffer();
        var all = sut.Append(B("a\r")).Concat(sut.Append(B("\nb\n"))).ToList();
        Assert.Equal(new[] { "a", "b" }, all.Select(l => l.Text));
    }

    [Fact]
    public void Multibyte_character_split_across_packets_is_not_garbled()
    {
        var sut = new LineBuffer();
        var bytes = B("貓\n");
        var all = sut.Append(bytes.AsSpan(0, 1)).Concat(sut.Append(bytes.AsSpan(1))).ToList();
        Assert.Single(all);
        Assert.Equal("貓", all[0].Text);
        Assert.DoesNotContain('\uFFFD', all[0].Text);
    }

    [Fact]
    public void Long_line_without_newline_is_cut_at_max_length()
    {
        var sut = new LineBuffer(maxLineLength: 4096);
        var lines = sut.Append(B(new string('x', 10_000)));
        Assert.All(lines, l => Assert.True(l.Text.Length <= 4096));
        Assert.Equal(10_000, lines.Sum(l => l.Text.Length) + sut.Pending.Length);
    }

    [Fact]
    public void Raw_holds_the_bytes_of_the_line_including_terminator()
    {
        var sut = new LineBuffer();
        var line = Assert.Single(sut.Append(B("hi\r\n")));
        Assert.Equal(new byte[] { 0x68, 0x69, 0x0D, 0x0A }, line.Raw);
    }

    [Fact]
    public void Flush_returns_the_pending_text_and_clears_it()
    {
        var sut = new LineBuffer();
        sut.Append(B("abc"));
        var line = sut.Flush();
        Assert.Equal("abc", line!.Text);
        Assert.Equal("", sut.Pending);
        Assert.Null(sut.Flush());
    }
}
