using System.Security.Cryptography;
using CatToolBox.Core.Apify;
using CatToolBox.Infrastructure.Apify;
using CatToolBox.Infrastructure.Settings;
using CatToolBox.TestSupport;
using Microsoft.Extensions.Logging.Abstractions;

namespace CatToolBox.Infrastructure.Tests.Apify;

public sealed class ApifyStorageTests : IDisposable
{
    private readonly TempRoot _root = new();

    public void Dispose() => _root.Dispose();

    private string StoreFile => Path.Combine(_root.Paths.ApifyDirectory, "store.json");
    private string TokenFile => Path.Combine(_root.Paths.SecretsDirectory, "apify-token");

    private JsonSettingsService AppSettingsService() => new(_root.Paths, TimeProvider.System, NullLogger<JsonSettingsService>.Instance);
    private ApifySettingsStore Settings() => new(AppSettingsService(), new CatToolBox.Infrastructure.Calendar.DpapiSecretStore(_root.Paths, NullLogger<CatToolBox.Infrastructure.Calendar.DpapiSecretStore>.Instance));
    private PostStore Posts() => new(_root.Paths, TimeProvider.System, NullLogger<PostStore>.Instance);

    private void Put(string path, string content)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        File.WriteAllText(path, content);
    }

    [Fact]
    public void Apify_settings_are_saved_in_the_app_settings_file()
    {
        var sut = Settings();

        sut.Update(sut.Current with { SourceId = "one-file" });

        Assert.Contains("one-file", File.ReadAllText(_root.Paths.SettingsPath));
    }

    [Fact]
    public void Apify_undecryptable_token_reads_as_empty_and_file_is_kept()
    {
        var garbage = Convert.ToBase64String([1, 2, 3, 4]);
        Put(TokenFile, garbage);

        Assert.Equal("", Settings().Token);
        Assert.Equal(garbage, File.ReadAllText(TokenFile));
    }

    [Fact]
    public void Apify_set_token_never_writes_plain_text()
    {
        var sut = Settings();

        sut.SetToken("  apify_api_plain  ");
        sut.Update(sut.Current with { SourceId = "x" });

        Assert.Equal("apify_api_plain", sut.Token);
        foreach (var file in Directory.EnumerateFiles(_root.Paths.Root, "*", SearchOption.AllDirectories))
            Assert.DoesNotContain("apify_api_plain", File.ReadAllText(file));
        Assert.Equal("apify_api_plain", Settings().Token);
    }

    [Fact]
    public void Apify_update_normalizes_persists_and_raises_changed()
    {
        var sut = Settings();
        var raised = 0;
        sut.Changed += (_, _) => raised++;

        sut.Update(sut.Current with { PollIntervalMinutes = 1 });

        Assert.Equal(5, Settings().Current.PollIntervalMinutes);
        Assert.Equal(1, raised);
    }

    [Fact]
    public void Apify_legacy_store_loads()
    {
        Put(StoreFile, """
            { "Seen": ["a", "b"], "Matches": [ { "Id": "a", "Owner": "club", "Caption": "hi", "Url": "https://x/a", "ImageUrl": "https://x/i.jpg",
              "PostedAt": "2026-11-01T02:03:04+00:00", "MatchedKeyword": "k", "FoundAt": "2026-11-02T10:00:00.1234567+08:00" },
              { "Id": "b", "Owner": null, "Caption": null }, null ] }
            """);

        var sut = Posts();

        Assert.False(sut.IsEmpty);
        Assert.False(sut.MarkSeen("b"));
        Assert.Equal(["a", "b"], sut.Matches.Select(p => p.Id));
        Assert.NotEqual(default, sut.Matches[0].FoundAt);
        Assert.Equal(("", ""), (sut.Matches[1].Owner, sut.Matches[1].Caption));
    }

    [Fact]
    public void Apify_store_saves_and_keeps_at_most_500_matches()
    {
        var sut = Posts();
        for (var i = 0; i < 501; i++)
        {
            sut.MarkSeen($"{i}");
            sut.AddMatch(new ApifyPost { Id = $"{i}" });
        }
        sut.Save();

        var reloaded = Posts();

        Assert.Equal(500, reloaded.Matches.Count);
        Assert.Equal("500", reloaded.Matches[0].Id);
        Assert.False(reloaded.MarkSeen("0"));
        Assert.False(File.Exists(StoreFile + ".tmp"));
    }

    [Theory]
    [InlineData("{ broken")]
    [InlineData("null")]
    public void Apify_corrupt_store_is_copied_aside(string content)
    {
        Put(StoreFile, content);

        var sut = Posts();

        Assert.True(sut.IsEmpty);
        var copy = Assert.Single(Directory.GetFiles(_root.Paths.ApifyDirectory, "store.json.corrupt-*"));
        Assert.Equal(content, File.ReadAllText(copy));
    }

    [Fact]
    public void Apify_an_unreadable_store_is_never_overwritten()
    {
        Put(StoreFile, """{"Seen":["keep"],"Matches":[]}""");
        PostStore sut;
        using (new FileStream(StoreFile, FileMode.Open, FileAccess.Read, FileShare.None))
            sut = Posts();

        sut.MarkSeen("new");
        sut.Save();

        Assert.Contains("keep", File.ReadAllText(StoreFile));
    }
}
