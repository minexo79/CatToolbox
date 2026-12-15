using System.Text;
using System.Text.Json;
using CatToolBox.App.Localization;
using CatToolBox.App.Terminals;
using CatToolBox.App.ViewModels.Terminals;
using CatToolBox.Core.Terminals;

namespace CatToolBox.App.Tests.Terminals;

public sealed class FakeSecretStore : ISshSecretStore
{
    public Dictionary<string, string> Items { get; } = new();
    public int SetCalls { get; private set; }

    public string? Get(string host, int port, string user) => Items.GetValueOrDefault($"{host}:{port}:{user}");

    public void Set(string host, int port, string user, string secret)
    {
        SetCalls++;
        Items[$"{host}:{port}:{user}"] = secret;
    }

    public void Remove(string host, int port, string user) => Items.Remove($"{host}:{port}:{user}");
}

[Collection("Translator")]
public sealed class TextConsoleViewModelTests : IAsyncLifetime
{
    private readonly TerminalHarness _h = new();
    private readonly FakeSecretStore _secrets = new();
    private readonly TextConsoleViewModel _sut;

    public TextConsoleViewModelTests()
    {
        Translator.Instance.UseLoader(_ => new Dictionary<string, string>());
        _sut = _h.NewConsole(_secrets);
    }

    public Task InitializeAsync() => Task.CompletedTask;

    public async Task DisposeAsync()
    {
        await _sut.DisposeAsync();
        Translator.Instance.UseLoader(null);
    }

    private static byte[] B(string s) => Encoding.UTF8.GetBytes(s);

    private async Task<FakeTransport> ConnectAsync()
    {
        await _sut.ConnectCommand.ExecuteAsync(null);
        return _h.Factory.Last;
    }

    [Fact]
    public void Console_offers_all_four_kinds() =>
        Assert.Equal(new[] { TransportKind.Serial, TransportKind.Tcp, TransportKind.Udp, TransportKind.Ssh }, _sut.Settings.Kinds.Select(k => k.Value));

    [Fact]
    public async Task Submit_sends_text_plus_newline_and_clears_input()
    {
        var t = await ConnectAsync();
        _sut.InputText = "ls -l";
        await _sut.SubmitCommand.ExecuteAsync(null);

        Assert.Equal(B("ls -l\r\n"), Assert.Single(t.Sent));
        Assert.Equal("", _sut.InputText);
    }

    [Fact]
    public async Task Submit_with_empty_input_still_sends_the_newline()
    {
        var t = await ConnectAsync();
        await _sut.SubmitCommand.ExecuteAsync(null);
        Assert.Equal(B("\r\n"), Assert.Single(t.Sent));
    }

    [Fact]
    public async Task The_newline_follows_the_setting()
    {
        var t = await ConnectAsync();
        _sut.NewLine = NewLineMode.Lf;
        _sut.InputText = "x";
        await _sut.SubmitCommand.ExecuteAsync(null);
        Assert.Equal(B("x\n"), Assert.Single(t.Sent));
    }

    [Fact]
    public async Task Submit_is_disabled_when_not_connected()
    {
        Assert.False(_sut.SubmitCommand.CanExecute(null));
        await ConnectAsync();
        Assert.True(_sut.SubmitCommand.CanExecute(null));
    }

    [Fact]
    public async Task History_up_down_walks_previous_commands_and_stops_at_the_ends()
    {
        await ConnectAsync();
        foreach (var cmd in new[] { "one", "two", "three" })
        {
            _sut.InputText = cmd;
            await _sut.SubmitCommand.ExecuteAsync(null);
        }

        _sut.HistoryUpCommand.Execute(null);
        Assert.Equal("three", _sut.InputText);
        _sut.HistoryUpCommand.Execute(null);
        _sut.HistoryUpCommand.Execute(null);
        _sut.HistoryUpCommand.Execute(null); // stops at the oldest
        Assert.Equal("one", _sut.InputText);
        _sut.HistoryDownCommand.Execute(null);
        Assert.Equal("two", _sut.InputText);
        _sut.HistoryDownCommand.Execute(null);
        _sut.HistoryDownCommand.Execute(null); // past the newest: empty line again
        Assert.Equal("", _sut.InputText);
        _sut.HistoryDownCommand.Execute(null);
        Assert.Equal("", _sut.InputText);
    }

    [Fact]
    public async Task History_keeps_at_most_200_entries()
    {
        await ConnectAsync();
        for (var i = 0; i < 250; i++)
        {
            _sut.InputText = $"cmd{i}";
            await _sut.SubmitCommand.ExecuteAsync(null);
        }

        Assert.Equal(200, _sut.HistoryCount);
        for (var i = 0; i < 300; i++) _sut.HistoryUpCommand.Execute(null);
        Assert.Equal("cmd50", _sut.InputText);
    }

    [Fact]
    public async Task Ctrl_c_sends_0x03()
    {
        var t = await ConnectAsync();
        await _sut.SendCtrlCCommand.ExecuteAsync(null);
        Assert.Equal(new byte[] { 3 }, Assert.Single(t.Sent));
    }

    [Fact]
    public async Task Received_text_reaches_the_document_and_prompts_are_kept()
    {
        var t = await ConnectAsync();
        t.Raise(B("hello\npi$ "));
        _sut.Session.Flush();
        _sut.Session.Flush(); // a quiet tick turns the unfinished line into a row

        Assert.Equal(new[] { "hello", "pi$ " }, _sut.Document.Lines.Select(l => string.Concat(l.Runs.Select(r => r.Text))));
    }

    [Fact]
    public async Task A_failure_is_written_into_the_document_as_an_info_line()
    {
        var t = await ConnectAsync();
        t.Raise(TransportState.Failed, "Terminal.Error.Closed");
        Assert.True(_sut.Document.Lines[^1].IsInfo);
    }

    private void UseSsh(SshAuth auth = SshAuth.Password)
    {
        _sut.Settings.Kind = TransportKind.Ssh;
        _sut.Settings.SshHost = "pi.local";
        _sut.Settings.SshUser = "pi";
        _sut.Settings.SshAuthMode = auth;
    }

    [Fact]
    public async Task Ssh_connect_passes_the_password_to_the_factory_and_does_not_store_it_by_default()
    {
        UseSsh();
        _sut.Password = "hunter2";

        await ConnectAsync();

        var (options, credentials) = Assert.Single(_h.Factory.Requests);
        Assert.IsType<SshOptions>(options);
        Assert.Equal("hunter2", credentials!.Password);
        Assert.Equal(0, _secrets.SetCalls);
        Assert.DoesNotContain("hunter2", JsonSerializer.Serialize(_h.Settings.Current));
    }

    [Fact]
    public async Task Ssh_key_login_passes_the_passphrase()
    {
        UseSsh(SshAuth.KeyFile);
        _sut.Passphrase = "open sesame";
        await ConnectAsync();
        Assert.Equal("open sesame", _h.Factory.Requests[0].Credentials!.Passphrase);
    }

    [Fact]
    public async Task Ssh_connect_with_remember_stores_the_password_in_the_secret_store_and_prefills_next_time()
    {
        UseSsh();
        _sut.RememberPassword = true;
        _sut.Password = "hunter2";
        await ConnectAsync();

        Assert.Equal("hunter2", _secrets.Get("pi.local", 22, "pi"));
        Assert.DoesNotContain("hunter2", JsonSerializer.Serialize(_h.Settings.Current));

        var next = _h.NewConsole(_secrets);
        Assert.Equal("hunter2", next.Password);
        await next.DisposeAsync();
    }

    [Fact]
    public async Task Turning_remember_off_forgets_the_stored_password()
    {
        UseSsh();
        _sut.RememberPassword = true;
        _sut.Password = "hunter2";
        await ConnectAsync();

        _sut.RememberPassword = false;

        Assert.Null(_secrets.Get("pi.local", 22, "pi"));
    }

    [Fact]
    public async Task Non_ssh_connections_pass_no_credentials()
    {
        _sut.Settings.Kind = TransportKind.Tcp;
        await ConnectAsync();
        Assert.Null(_h.Factory.Requests[0].Credentials);
    }

    [Fact]
    public async Task Clear_empties_the_document()
    {
        var t = await ConnectAsync();
        t.Raise(B("a\n"));
        _sut.Session.Flush();
        _sut.ClearCommand.Execute(null);
        Assert.Empty(_sut.Document.Lines);
    }
}
