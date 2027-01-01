using CatToolBox.Core.Updates;

namespace CatToolBox.Core.Tests.Updates;

public sealed class UpdateCheckTests
{
    private sealed class Source(Func<ReleaseInfo?> answer) : IReleaseSource
    {
        public Task<ReleaseInfo?> GetLatestAsync(CancellationToken ct) => Task.FromResult(answer());
    }

    private static UpdateCheckService Service(string current, Func<ReleaseInfo?> answer) => new(new Source(answer), current);

    [Theory]
    [InlineData("v0.3.2", "0.3.2")]
    [InlineData("0.3.2", "0.3.2")]
    [InlineData("V1.2", "1.2.0")]
    [InlineData("0.3.0+abcdef1234", "0.3.0")]
    [InlineData("0.4.0-rc.1", "0.4.0")]
    [InlineData("  v0.3.2 ", "0.3.2")]
    public void A_version_text_is_read_without_the_v_the_build_hash_or_the_suffix(string text, string expected)
    {
        Assert.True(ReleaseVersion.TryParse(text, out var version));
        Assert.Equal(Version.Parse(expected), version);
    }

    [Theory]
    [InlineData("")]
    [InlineData(null)]
    [InlineData("latest")]
    [InlineData("v")]
    [InlineData("1.2.3.4.5")]
    public void Anything_else_is_not_a_version(string? text) => Assert.False(ReleaseVersion.TryParse(text, out _));

    [Theory]
    [InlineData("v0.3.2", "0.3.0+abc", true)]
    [InlineData("v0.10.0", "0.9.0", true)]      // numbers, not text
    [InlineData("v0.3.0", "0.3.0+abc", false)]
    [InlineData("v0.2.1", "0.3.0", false)]
    [InlineData("v0.5.0", "0.5.0-rc1+abc", true)]     // the release replaces its own candidate
    [InlineData("v0.5.0-rc1", "0.5.0-rc1", false)]
    [InlineData("v0.5.0-rc1", "0.5.0", false)]
    [InlineData("junk", "0.3.0", false)]
    [InlineData("v0.3.2", "junk", false)]
    public void Only_a_higher_release_is_newer(string latest, string current, bool newer) =>
        Assert.Equal(newer, ReleaseVersion.IsNewer(latest, current));

    [Fact]
    public async Task A_newer_release_is_Available_with_its_address()
    {
        var release = new ReleaseInfo("v0.3.2", "https://example.test/r");
        var result = await Service("0.3.0", () => release).CheckAsync();
        Assert.Equal(new UpdateResult(UpdateStatus.Available, release), result);
    }

    [Theory]
    [InlineData("v0.3.0")]
    [InlineData("v0.2.0")]
    public async Task The_same_or_an_older_release_is_UpToDate(string tag)
    {
        var result = await Service("0.3.0+abc", () => new ReleaseInfo(tag, "https://example.test/r")).CheckAsync();
        Assert.Equal(UpdateStatus.UpToDate, result.Status);
    }

    [Fact]
    public async Task No_release_at_all_is_UpToDate()
    {
        Assert.Equal(UpdateStatus.UpToDate, (await Service("0.3.0", () => null).CheckAsync()).Status);
    }

    [Fact]
    public async Task A_source_that_fails_gives_Failed_and_does_not_throw()
    {
        var result = await Service("0.3.0", () => throw new ReleaseSourceException("down")).CheckAsync();
        Assert.Equal(UpdateStatus.Failed, result.Status);
    }

    [Fact]
    public async Task A_tag_that_is_not_a_version_gives_Failed_so_it_is_not_reported_as_up_to_date()
    {
        var result = await Service("0.3.0", () => new ReleaseInfo("nightly", "https://example.test/r")).CheckAsync();
        Assert.Equal(UpdateStatus.Failed, result.Status);
    }
}
