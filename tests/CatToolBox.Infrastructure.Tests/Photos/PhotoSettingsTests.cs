using Microsoft.Extensions.Logging.Abstractions;
using CatToolBox.Core.Abstractions;
using CatToolBox.Core.Photos;
using CatToolBox.Infrastructure.Settings;
using CatToolBox.TestSupport;

namespace CatToolBox.Infrastructure.Tests.Photos;

public sealed class PhotoSettingsTests : IDisposable
{
    private readonly TempRoot _root = new();

    public void Dispose() => _root.Dispose();

    private JsonSettingsService Create() => new(_root.Paths, TimeProvider.System, NullLogger<JsonSettingsService>.Instance);

    [Fact]
    public void A_settings_file_without_photos_gets_the_defaults_and_keeps_the_rest()
    {
        _root.Paths.EnsureCreated();
        File.WriteAllText(_root.Paths.SettingsPath, """{ "ToastSeconds": 12 }""");

        var s = Create().Current;

        Assert.Equal(12, s.ToastSeconds);
        Assert.Equal(("", "", 2, 40), (s.Photos.StagingFolder, s.Photos.OutputFolder, s.Photos.BurstSeconds, s.Photos.BlurRatioPercent));
        Assert.Contains("cr3", s.Photos.PhotoExtensions.Split(' '));
        Assert.DoesNotContain("heic", s.Photos.PhotoExtensions.Split(' '));
        Assert.Contains("m2ts", s.Photos.VideoExtensions.Split(' '));
    }

    [Theory]
    [InlineData(0, 0, 1, 1)]
    [InlineData(999, 100, 60, 99)]
    public void Numbers_are_clamped(int seconds, int ratio, int expectedSeconds, int expectedRatio)
    {
        var service = Create();

        service.Update(new AppSettings { Photos = new PhotoSettings { BurstSeconds = seconds, BlurRatioPercent = ratio } });

        Assert.Equal((expectedSeconds, expectedRatio), (service.Current.Photos.BurstSeconds, service.Current.Photos.BlurRatioPercent));
    }

    [Fact]
    public void Extensions_are_lower_case_without_dots_and_an_empty_list_falls_back_to_the_default()
    {
        var normalized = new PhotoSettings { PhotoExtensions = " .JPG, Cr2  jpg ", VideoExtensions = "  " }.Normalize();

        Assert.Equal("jpg cr2", normalized.PhotoExtensions);
        Assert.Equal(new PhotoSettings().VideoExtensions, normalized.VideoExtensions);
    }

    [Fact]
    public void The_photo_database_sits_next_to_the_todo_database()
    {
        Assert.Equal(Path.Combine(_root.Paths.DataDirectory, "photos.db"), _root.Paths.PhotoDatabasePath);
    }
}
