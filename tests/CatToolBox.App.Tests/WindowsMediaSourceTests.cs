using System.IO;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using CatToolBox.App.Services;
using CatToolBox.Riserbot;

namespace CatToolBox.App.Tests;

public sealed class WindowsMediaSourceTests
{
    [Theory]
    [InlineData("Spotify.exe", "Spotify")]
    [InlineData("chrome.exe", "chrome")]
    [InlineData("SpotifyAB.SpotifyMusic_zpdnekdrzrea0!Spotify", "SpotifyMusic")]
    [InlineData("", "")]
    [InlineData(null, "")]
    public void The_app_id_becomes_a_short_name(string? id, string expected) =>
        Assert.Equal(expected, WindowsMediaSource.AppName(id));

    private static byte[] Png(int w, int h)
    {
        var pixels = new byte[w * h * 4];
        new Random(1).NextBytes(pixels);   // noise: the hardest thing for JPEG
        var bmp = BitmapSource.Create(w, h, 96, 96, PixelFormats.Bgra32, null, pixels, w * 4);
        var enc = new PngBitmapEncoder();
        enc.Frames.Add(BitmapFrame.Create(bmp));
        using var ms = new MemoryStream();
        enc.Save(ms);
        return ms.ToArray();
    }

    [Fact]
    public void A_big_cover_becomes_a_small_jpeg_that_fits()
    {
        var jpeg = WindowsMediaSource.Encode(new MemoryStream(Png(640, 640)));
        Assert.NotNull(jpeg);
        Assert.True(jpeg!.Length <= MediaFrames.MaxArtBytes);
        var frame = BitmapDecoder.Create(new MemoryStream(jpeg), BitmapCreateOptions.None, BitmapCacheOption.OnLoad).Frames[0];
        Assert.Equal(WindowsMediaSource.CoverSize, frame.PixelWidth);
        Assert.Equal(WindowsMediaSource.CoverSize, frame.PixelHeight);
    }

    [Fact]
    public void A_wide_cover_keeps_its_shape_and_a_small_one_is_not_enlarged()
    {
        var wide = BitmapDecoder.Create(new MemoryStream(WindowsMediaSource.Encode(new MemoryStream(Png(400, 200)))!), BitmapCreateOptions.None, BitmapCacheOption.OnLoad).Frames[0];
        Assert.Equal(WindowsMediaSource.CoverSize, wide.PixelWidth);
        Assert.Equal(WindowsMediaSource.CoverSize / 2, wide.PixelHeight);
        var small = BitmapDecoder.Create(new MemoryStream(WindowsMediaSource.Encode(new MemoryStream(Png(40, 40)))!), BitmapCreateOptions.None, BitmapCacheOption.OnLoad).Frames[0];
        Assert.Equal(40, small.PixelWidth);
    }
}
