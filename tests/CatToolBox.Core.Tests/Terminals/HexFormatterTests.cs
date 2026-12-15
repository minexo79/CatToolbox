using CatToolBox.Core.Terminals;

namespace CatToolBox.Core.Tests.Terminals;

public sealed class HexFormatterTests
{
    [Fact]
    public void Dump_of_twenty_bytes_gives_two_rows()
    {
        var rows = HexFormatter.Dump(Enumerable.Range(0x41, 20).Select(i => (byte)i).ToArray()).ToList();
        Assert.Equal(2, rows.Count);
        Assert.StartsWith("00000000  ", rows[0]);
        Assert.StartsWith("00000010  ", rows[1]);
    }

    [Fact]
    public void Dump_shows_hex_and_ascii_with_dots_for_unprintable()
    {
        var row = Assert.Single(HexFormatter.Dump(new byte[] { 0x41, 0x42, 0x00 }));
        Assert.Contains("41 42 00", row);
        Assert.EndsWith("AB.", row.TrimEnd());
    }

    [Fact]
    public void TryParse_reads_spaced_hex()
    {
        Assert.True(HexFormatter.TryParse("41 42 0D", out var bytes));
        Assert.Equal(new byte[] { 0x41, 0x42, 0x0D }, bytes);
    }

    [Theory]
    [InlineData("4G")]
    [InlineData("414")]
    [InlineData("")]
    [InlineData("   ")]
    public void TryParse_rejects_invalid_text(string text) => Assert.False(HexFormatter.TryParse(text, out _));
}
