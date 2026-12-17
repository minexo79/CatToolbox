using CatToolBox.App.Startup;

namespace CatToolBox.App.Tests;

public sealed class StartupGuardTests
{
    private readonly List<string> _messages = [];
    private readonly List<int> _exitCodes = [];

    private Task<bool> RunAsync(Func<Task> startup) =>
        StartupGuard.RunAsync(startup, @"C:\somewhere\logs", _messages.Add, _exitCodes.Add);

    [Fact]
    public async Task TC_APP_START_01_Successful_startup_shows_nothing_and_keeps_running()
    {
        Assert.True(await RunAsync(() => Task.CompletedTask));

        Assert.Empty(_messages);
        Assert.Empty(_exitCodes);
    }

    [Fact]
    public async Task TC_APP_START_02_Failed_startup_tells_the_user_and_exits_with_code_1()
    {
        var ok = await RunAsync(async () =>
        {
            await Task.Yield();
            throw new InvalidOperationException("table \"Categories\" already exists");
        });

        Assert.False(ok);
        var message = Assert.Single(_messages);
        Assert.Contains("table \"Categories\" already exists", message);
        Assert.Contains(@"C:\somewhere\logs", message);
        Assert.Equal([1], _exitCodes);
    }

    [Fact]
    public async Task TC_APP_START_03_Exits_even_when_the_message_cannot_be_shown()
    {
        var ok = await StartupGuard.RunAsync(
            () => throw new InvalidOperationException("boom"), "logs",
            _ => throw new InvalidOperationException("no UI"), _exitCodes.Add);

        Assert.False(ok);
        Assert.Equal([1], _exitCodes);
    }
}
