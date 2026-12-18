namespace CatToolBox.Riserbot.Tests;

/// <summary>The websocket messages of swupdate's web server, as a real Pi sends them (every value is a string).</summary>
public sealed class SwUpdateMessagesTests
{
    [Fact]
    public void A_step_message_becomes_Progress_with_its_percent_and_step_text()
    {
        var e = SwUpdateMessages.Parse("""{ "type": "step", "number": "3", "step": "2", "name": "rootfs.ext4.gz", "percent": "100" }""");
        Assert.Equal(new SwUpdateEvent(SwUpdateKind.Progress, 100, "2/3 rootfs.ext4.gz"), e);
    }

    [Fact]
    public void A_text_message_becomes_Message_without_a_percent()
    {
        var e = SwUpdateMessages.Parse("""{ "type": "message", "level": "6", "text": "SWUPDATE successful !" }""");
        Assert.Equal(new SwUpdateEvent(SwUpdateKind.Message, -1, "SWUPDATE successful !"), e);
    }

    [Fact]
    public void An_info_message_reads_its_text_from_the_source_key()
    {
        var e = SwUpdateMessages.Parse("""{ "type": "info", "source": "Installing…" }""");
        Assert.Equal(new SwUpdateEvent(SwUpdateKind.Message, -1, "Installing…"), e);
    }

    [Fact]
    public void Status_SUCCESS_is_Success_and_FAILURE_is_Failure()
    {
        Assert.Equal(SwUpdateKind.Success, SwUpdateMessages.Parse("""{ "type": "status", "status": "SUCCESS" }""")!.Kind);
        Assert.Equal(SwUpdateKind.Failure, SwUpdateMessages.Parse("""{ "type": "status", "status": "FAILURE" }""")!.Kind);
    }

    [Theory]
    [InlineData("""{ "type": "status", "status": "DONE" }""")]      // only the end of the post-update command, not a result
    [InlineData("""{ "type": "status", "status": "START" }""")]
    [InlineData("""{ "type": "status", "status": "RUN" }""")]
    [InlineData("""{ "type": "source", "source": "WEBSERVER" }""")]
    [InlineData("""{ "type": "zzz" }""")]
    [InlineData("{}")]
    [InlineData("[1]")]
    [InlineData("not json")]
    [InlineData("")]
    public void Everything_else_gives_null(string json) => Assert.Null(SwUpdateMessages.Parse(json));

    [Theory]
    [InlineData("\"7\"", 7)]
    [InlineData("7", 7)]
    [InlineData("\"250\"", 100)]
    [InlineData("\"-5\"", 0)]
    public void Percent_as_text_or_number_is_clamped_to_0_100(string percent, int expected)
    {
        var e = SwUpdateMessages.Parse($$"""{ "type": "step", "number": "1", "step": "1", "name": "a", "percent": {{percent}} }""");
        Assert.Equal(expected, e!.Percent);
    }

    [Fact]
    public void A_step_with_a_non_numeric_percent_gives_null()
    {
        Assert.Null(SwUpdateMessages.Parse("""{ "type": "step", "number": "1", "step": "1", "name": "a", "percent": "x" }"""));
    }
}
