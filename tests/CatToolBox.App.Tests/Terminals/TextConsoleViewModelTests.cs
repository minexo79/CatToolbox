using System.Text;
using System.Text.Json;
using System.Windows.Input;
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
    public async Task Typing_sends_the_text_at_once()
    {
        var t = await ConnectAsync();
        await _sut.SendTextAsync("ls");
        Assert.Equal(B("ls"), Assert.Single(t.Sent));
    }

    [Fact]
    public async Task A_key_press_is_encoded_and_sent()
    {
        var t = await ConnectAsync();
        await _sut.SendKeyAsync(Key.Enter, ModifierKeys.None);
        await _sut.SendKeyAsync(Key.C, ModifierKeys.Control);
        Assert.Equal(new[] { B("\r\n"), new byte[] { 3 } }, t.Sent);
    }

    [Fact]
    public async Task Enter_over_ssh_sends_only_a_carriage_return()
    {
        UseSsh();
        var t = await ConnectAsync();
        await _sut.SendKeyAsync(Key.Enter, ModifierKeys.None);
        Assert.Equal(B("\r"), Assert.Single(t.Sent));
    }

    [Fact]
    public async Task A_key_that_is_not_a_control_key_sends_nothing_and_is_not_handled()
    {
        var t = await ConnectAsync();
        Assert.False(await _sut.SendKeyAsync(Key.A, ModifierKeys.None));
        Assert.Empty(t.Sent);
        Assert.True(await _sut.SendKeyAsync(Key.Back, ModifierKeys.None));
    }

    [Fact]
    public async Task Paste_turns_line_breaks_into_Enter()
    {
        var t = await ConnectAsync();
        await _sut.PasteAsync("a\r\nb\nc");
        Assert.Equal(B("a\r\nb\r\nc"), Assert.Single(t.Sent));
    }

    [Fact]
    public async Task Nothing_is_sent_while_not_connected()
    {
        await _sut.SendTextAsync("x");
        await _sut.SendKeyAsync(Key.Enter, ModifierKeys.None);
        await _sut.PasteAsync("y");
        Assert.Empty(_h.Factory.Created);
    }

    [Fact]
    public async Task Received_bytes_reach_the_screen_at_once_and_a_split_character_is_rejoined()
    {
        var t = await ConnectAsync();
        var cat = B("貓");
        t.Raise(B("hello\r\npi$ "));
        t.Raise(cat[..1]);
        t.Raise(cat[1..]);
        _sut.Session.Flush();

        Assert.Equal(new[] { "hello", "pi$ 貓" }, _sut.Document.Lines.Select(l => l.Text));
    }

    [Fact]
    public async Task Echo_from_the_remote_shell_edits_the_line_like_a_terminal()
    {
        var t = await ConnectAsync();
        t.Raise(B("pi$ ls"));
        t.Raise(B("\b\e[K"));
        _sut.Session.Flush();
        Assert.Equal("pi$ l", Assert.Single(_sut.Document.Lines).Text);
    }

    [Fact]
    public async Task A_failure_is_written_into_the_document_as_an_info_line()
    {
        var t = await ConnectAsync();
        t.Raise(TransportState.Failed, "Terminal.Error.Closed");
        Assert.True(_sut.Document.Lines[^1].IsInfo);
    }

    [Fact]
    public async Task The_cursor_shows_only_while_connected()
    {
        Assert.False(_sut.Document.CursorVisible);
        var t = await ConnectAsync();
        Assert.True(_sut.Document.CursorVisible);
        t.Raise(TransportState.Disconnected, null);
        Assert.False(_sut.Document.CursorVisible);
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
        Assert.DoesNotContain(_sut.Document.Lines, l => l.Text.Length > 0);
    }
}
