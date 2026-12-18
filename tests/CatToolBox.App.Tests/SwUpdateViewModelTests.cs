using System.IO;
using CatToolBox.App.Localization;
using CatToolBox.App.Services;
using CatToolBox.App.ViewModels.Riserbot;
using CatToolBox.Core.Riserbot;
using CatToolBox.Riserbot;

namespace CatToolBox.App.Tests;

public sealed class SwUpdateViewModelTests : IDisposable
{
    private sealed class FakeClient : ISwUpdateClient
    {
        public SwUpdateResult Result { get; set; } = new(SwUpdateOutcome.Success);
        public Action<IProgress<double>, IProgress<SwUpdateEvent>>? Script { get; set; }
        public TaskCompletionSource? Gate { get; set; }
        public List<string> Paths { get; } = [];
        public CancellationToken Token;

        public async Task<SwUpdateResult> UploadAsync(string path, IProgress<double> fraction, IProgress<SwUpdateEvent> events, CancellationToken ct)
        {
            Paths.Add(path);
            Token = ct;
            Script?.Invoke(fraction, events);
            if (Gate is not null)
            {
                try { await Gate.Task.WaitAsync(ct); }
                catch (OperationCanceledException) { return new(SwUpdateOutcome.Cancelled); }
            }
            return Result;
        }
    }

    private sealed class FakeDialogs : ISwUpdateDialogs
    {
        public string? Picked { get; set; }
        public bool Confirm { get; set; } = true;
        public List<(string Host, string File, long Bytes)> Asked { get; } = [];
        public string? PickFile() => Picked;
        public Task<bool> ConfirmAsync(string host, string fileName, long bytes)
        {
            Asked.Add((host, fileName, bytes));
            return Task.FromResult(Confirm);
        }
    }

    private sealed class Settings : IRiserbotSettingsStore
    {
        public RiserbotSettings Current { get; set; } = new() { Host = "pi.test" };
        public string Token => "";
        public event EventHandler? Changed { add { } remove { } }
        public void Update(RiserbotSettings settings) => Current = settings;
        public bool SetToken(string token) => true;
    }

    private readonly FakeClient _client = new();
    private readonly FakeDialogs _dialogs = new();
    private readonly string _dir = Path.Combine(Path.GetTempPath(), "cattoolbox-swuvm-" + Guid.NewGuid().ToString("N"));

    public SwUpdateViewModelTests() => Directory.CreateDirectory(_dir);
    public void Dispose() => Directory.Delete(_dir, true);

    private SwUpdateViewModel Create() => new(_client, new Settings(), _dialogs, new ImmediateDispatcher());
    private static string T(string key, params object[] args) => Translator.Instance.Get(key, args);

    private string File(string name, string content = "x")
    {
        var path = Path.Combine(_dir, name);
        System.IO.File.WriteAllText(path, content);
        return path;
    }

    private SwUpdateViewModel WithFile(string name = "a.swu", string content = "x")
    {
        var sut = Create();
        sut.FilePath = File(name, content);
        return sut;
    }

    [Fact]
    public async Task Start_with_no_file_says_so_and_uploads_nothing()
    {
        var sut = Create();
        await sut.StartCommand.ExecuteAsync(null);
        Assert.Equal(T("SwUpdate.State.NoFile", ""), sut.StatusText);
        Assert.Empty(_client.Paths);
        Assert.Empty(_dialogs.Asked);
    }

    [Fact]
    public async Task A_missing_file_says_no_file()
    {
        var sut = Create();
        sut.FilePath = Path.Combine(_dir, "gone.swu");
        await sut.StartCommand.ExecuteAsync(null);
        Assert.Equal(T("SwUpdate.State.NoFile", ""), sut.StatusText);
        Assert.Empty(_client.Paths);
    }

    [Fact]
    public async Task A_txt_file_is_not_a_swu()
    {
        var sut = WithFile("a.txt");
        await sut.StartCommand.ExecuteAsync(null);
        Assert.Equal(T("SwUpdate.State.NotSwu", ""), sut.StatusText);
        Assert.Empty(_client.Paths);
    }

    [Fact]
    public async Task An_empty_file_is_refused()
    {
        var sut = WithFile("a.swu", "");
        await sut.StartCommand.ExecuteAsync(null);
        Assert.Equal(T("SwUpdate.State.Empty", ""), sut.StatusText);
        Assert.Empty(_client.Paths);
    }

    [Fact]
    public async Task The_extension_check_ignores_case()
    {
        var sut = WithFile("A.SWU");
        await sut.StartCommand.ExecuteAsync(null);
        Assert.Single(_client.Paths);
    }

    [Fact]
    public async Task Declining_the_confirmation_uploads_nothing()
    {
        _dialogs.Confirm = false;
        var sut = WithFile();
        await sut.StartCommand.ExecuteAsync(null);
        Assert.Empty(_client.Paths);
        Assert.False(sut.IsBusy);
        Assert.Equal("", sut.StatusText);
    }

    [Fact]
    public async Task The_confirmation_shows_host_file_name_and_size()
    {
        var sut = WithFile("riserbot-os.swu", "12345");
        await sut.StartCommand.ExecuteAsync(null);
        Assert.Equal(("pi.test", "riserbot-os.swu", 5L), _dialogs.Asked.Single());
    }

    [Fact]
    public async Task Success_says_the_device_restarts_and_frees_the_buttons()
    {
        var sut = WithFile();
        await sut.StartCommand.ExecuteAsync(null);
        Assert.Equal(T("SwUpdate.State.Success", ""), sut.StatusText);
        Assert.False(sut.IsBusy);
        Assert.False(sut.CanCancel);
        Assert.Equal(100, sut.UploadPercent);
        Assert.Equal(100, sut.InstallPercent);
    }

    [Theory]
    [InlineData(SwUpdateOutcome.Failed, "Failed")]
    [InlineData(SwUpdateOutcome.Rejected, "Rejected")]
    [InlineData(SwUpdateOutcome.Unreachable, "Unreachable")]
    [InlineData(SwUpdateOutcome.ConnectionLost, "ConnectionLost")]
    public async Task Each_failure_outcome_has_its_own_message(SwUpdateOutcome outcome, string key)
    {
        _client.Result = new(outcome, "why");
        var sut = WithFile();
        await sut.StartCommand.ExecuteAsync(null);
        Assert.Equal(T("SwUpdate.State." + key, "why"), sut.StatusText);
        Assert.False(sut.IsBusy);
        Assert.Contains("why", sut.StatusText + string.Join('|', sut.Log), StringComparison.Ordinal);
    }

    [Fact]
    public async Task Progress_moves_the_bars_and_fills_the_log()
    {
        _client.Script = (up, ev) =>
        {
            up.Report(0.5);
            up.Report(1.0);
            ev.Report(new(SwUpdateKind.Progress, 10, "1/2 rootfs"));
            ev.Report(new(SwUpdateKind.Progress, 20, "1/2 rootfs"));   // same step: one log line
            ev.Report(new(SwUpdateKind.Message, -1, "hello"));
        };
        _client.Result = new(SwUpdateOutcome.Failed, "");
        var sut = WithFile();
        await sut.StartCommand.ExecuteAsync(null);
        Assert.Equal(["1/2 rootfs", "hello"], sut.Log);
        Assert.Equal(20, sut.InstallPercent);
        Assert.Equal(100, sut.UploadPercent);
    }

    [Fact]
    public async Task Cancel_is_only_available_while_uploading()
    {
        _client.Gate = new(TaskCreationOptions.RunContinuationsAsynchronously);
        IProgress<SwUpdateEvent>? events = null;
        _client.Script = (_, ev) => events = ev;
        var sut = WithFile();
        var run = sut.StartCommand.ExecuteAsync(null);
        Assert.True(sut.IsBusy);
        Assert.True(sut.CanCancel);
        Assert.True(sut.CancelCommand.CanExecute(null));

        events!.Report(new(SwUpdateKind.Progress, 1, "1/1 x"));   // the install began
        Assert.False(sut.CanCancel);
        Assert.False(sut.CancelCommand.CanExecute(null));
        Assert.Equal(T("SwUpdate.State.Installing", ""), sut.StatusText);

        _client.Gate.SetResult();
        await run;
    }

    [Fact]
    public async Task Cancelling_ends_as_Cancelled_and_allows_a_new_start()
    {
        _client.Gate = new(TaskCreationOptions.RunContinuationsAsynchronously);
        var sut = WithFile();
        var run = sut.StartCommand.ExecuteAsync(null);
        sut.CancelCommand.Execute(null);
        await run;
        Assert.Equal(T("SwUpdate.State.Cancelled", ""), sut.StatusText);
        Assert.False(sut.IsBusy);

        _client.Gate = null;
        await sut.StartCommand.ExecuteAsync(null);
        Assert.Equal(2, _client.Paths.Count);
    }

    [Fact]
    public async Task Starting_twice_uploads_once()
    {
        _client.Gate = new(TaskCreationOptions.RunContinuationsAsynchronously);
        var sut = WithFile();
        var first = sut.StartCommand.ExecuteAsync(null);
        Assert.False(sut.StartCommand.CanExecute(null));
        await sut.StartCommand.ExecuteAsync(null);   // ignored while busy
        _client.Gate.SetResult();
        await first;
        Assert.Single(_client.Paths);
    }

    [Fact]
    public async Task The_log_keeps_only_the_last_200_lines()
    {
        _client.Script = (_, ev) =>
        {
            for (var i = 0; i < 250; i++)
                ev.Report(new(SwUpdateKind.Message, -1, $"line {i}"));
        };
        var sut = WithFile();
        await sut.StartCommand.ExecuteAsync(null);
        Assert.Equal(200, sut.Log.Count);
        Assert.Equal("line 50", sut.Log[0]);
        Assert.Equal("line 249", sut.Log[^1]);
    }

    [Fact]
    public async Task Browse_takes_the_picked_file_and_keeps_the_old_one_when_cancelled()
    {
        var sut = Create();
        _dialogs.Picked = File("x.swu");
        sut.BrowseCommand.Execute(null);
        Assert.Equal("x.swu", sut.FileName);
        _dialogs.Picked = null;
        sut.BrowseCommand.Execute(null);
        Assert.Equal("x.swu", sut.FileName);
        await Task.CompletedTask;
    }
}
