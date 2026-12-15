using System.Text.Json;
using CatToolBox.Core.Apify;

namespace CatToolBox.Core.Tests.Apify;

public sealed class ApifyParsingTests
{
    private static ApifyPost? Parse(string json)
    {
        using var doc = JsonDocument.Parse(json);
        return PostParser.FromApifyItem(doc.RootElement);
    }

    [Theory]
    [InlineData("Looking for a PHOTOGRAPHER", "photographer")]
    [InlineData("招募攝影志工", "攝影志工")]
    [InlineData("photographer wanted - recap", null)]
    [InlineData("nothing here", null)]
    [InlineData("", null)]
    public void Apify_keyword_match(string text, string? expected)
    {
        var matcher = new KeywordMatcher(["攝影志工", " photographer ", ""], ["Recap"]);

        Assert.Equal(expected, matcher.FindMatch(text));
    }

    [Theory]
    [InlineData("""{"shortCode":"a","displayUrl":"https://x/p.jpg"}""", "https://x/p.jpg")]
    [InlineData("""{"shortCode":"a","images":["https://x/1.jpg","https://x/2.jpg"]}""", "https://x/1.jpg")]
    [InlineData("""{"shortCode":"a","images":[{"url":"https://x/o.jpg"}]}""", "https://x/o.jpg")]
    [InlineData("""{"shortCode":"a"}""", null)]
    public void Apify_post_photo_is_read_from_the_common_fields(string json, string? expected)
    {
        Assert.Equal(expected, Parse(json)!.ImageUrl);
    }

    [Fact]
    public void Apify_short_code_is_the_id_and_builds_the_url()
    {
        var post = Parse("""{"shortCode":"Ab1","id":"999","ownerUsername":"club","caption":"hi"}""")!;

        Assert.Equal("Ab1", post.Id);
        Assert.Equal("club", post.Owner);
        Assert.Equal("https://www.instagram.com/p/Ab1/", post.Url);
    }

    [Theory]
    [InlineData("""{"error":"not_found"}""")]
    [InlineData("""{"caption":"no id at all"}""")]
    [InlineData("""[1,2]""")]
    [InlineData("""null""")]
    public void Apify_unusable_items_are_skipped(string json) => Assert.Null(Parse(json));

    [Theory]
    [InlineData("\"2026-01-02T03:04:05.000Z\"")]
    [InlineData("1767323045")]
    [InlineData("1767323045000")]
    public void Apify_timestamp_formats(string timestamp)
    {
        var post = Parse($$"""{"id":"1","timestamp":{{timestamp}}}""")!;

        Assert.Equal(new DateTimeOffset(2026, 1, 2, 3, 4, 5, TimeSpan.Zero), post.PostedAt);
    }

    [Fact]
    public void Apify_wrong_field_types_do_not_throw()
    {
        var post = Parse("""{"id":5,"caption":{"text":"x"},"timestamp":99999999999999999,"ownerUsername":[1],"url":false}""")!;

        Assert.Equal("5", post.Id);
        Assert.Equal("", post.Caption);
        Assert.Equal("", post.Owner);
        Assert.Null(post.PostedAt);
    }

    [Theory]
    [InlineData("{帳號}|{關鍵字}|{內文}")]
    [InlineData("{account}|{keyword}|{content}")]
    public void Apify_template_placeholders_in_both_languages(string template)
    {
        var post = new ApifyPost { MatchedKeyword = "photo", Caption = "see {帳號}\nnow" };

        Assert.Equal("@club|photo|see {帳號} now", NotificationTemplate.Render(template, "unused", "@club", post));
    }

    [Fact]
    public void Apify_blank_template_uses_the_fallback_and_long_text_is_cut()
    {
        var post = new ApifyPost { Caption = new string('a', 250) };

        Assert.Equal(new string('a', 200) + "…", NotificationTemplate.Render("  ", "{content}", "x", post));
    }

    [Fact]
    public void Apify_settings_are_kept_inside_their_limits()
    {
        var s = new ApifySettings { RunsToCheck = 99, PollIntervalMinutes = 1, SourceId = "  abc  ", Keywords = [" a ", "a", ""] }.Normalize();

        Assert.Equal(20, s.RunsToCheck);
        Assert.Equal(5, s.PollIntervalMinutes);
        Assert.Equal("abc", s.SourceId);
        Assert.Equal(["a"], s.Keywords);
        Assert.Equal(1, new ApifySettings { RunsToCheck = 0 }.Normalize().RunsToCheck);
        Assert.Equal(10080, new ApifySettings { PollIntervalMinutes = int.MaxValue }.Normalize().PollIntervalMinutes);
    }
}
