using System.Text;
using System.Text.Json;
using CatToolBox.App.Localization;
using CatToolBox.App.Terminals;
using CatToolBox.App.ViewModels.Terminals;
using CatToolBox.Core.Terminals;

namespace CatToolBox.App.Tests.Terminals;

/// <summary>Stands in for the password dialog: answers with <see cref="Answer"/> (null = the user cancelled) and remembers what was asked.</summary>
public sealed class FakeLoginPrompt : ISshLoginPrompt
{
    public string? Answer { get; set; } = "";
    public List<(string Host, int Port, string User, bool Passphrase)> Asked { get; } = [];

    public Task<string?> AskAsync(string host, int port, string user, bool passphrase)
    {
        Asked.Add((host, port, user, passphrase));
        return Task.FromResult(Answer);
    }
}

[Collection("Translator")]
public sealed class TextConsoleViewModelTests : IAsyncLifetime
{
    private readonly TerminalHarness _h = new();
    private readonly FakeLoginPrompt _login = new();
    private readonly TextConsoleViewModel _sut;

    public TextConsoleViewModelTests()
    {
        Translator.Instance.UseLoader(_ => new Dictionary<string, string>());
        _sut = _h.NewConsole(_login);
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
    public void Console_offers_serial_and_ssh_only() =>
        Assert.Equal(new[] { TransportKind.Serial, TransportKind.Ssh }, _sut.Settings.Kinds.Select(k => k.Value));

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
        await _sut.SendKeyAsync(TerminalKey.Enter, TerminalModifiers.None);
        await _sut.SendKeyAsync(TerminalKey.C, TerminalModifiers.Control);
        Assert.Equal(new[] { B("\r\n"), new byte[] { 3 } }, t.Sent);
    }

    [Fact]
    public async Task Enter_over_ssh_sends_only_a_carriage_return()
    {
        UseSsh();
        var t = await ConnectAsync();
        await _sut.SendKeyAsync(TerminalKey.Enter, TerminalModifiers.None);
        Assert.Equal(B("\r"), Assert.Single(t.Sent));
    }

    [Fact]
    public async Task A_key_that_is_not_a_control_key_sends_nothing_and_is_not_handled()
    {
        var t = await ConnectAsync();
        Assert.False(await _sut.SendKeyAsync(TerminalKey.A, TerminalModifiers.None));
        Assert.Empty(t.Sent);
        Assert.True(await _sut.SendKeyAsync(TerminalKey.Back, TerminalModifiers.None));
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
        await _sut.SendKeyAsync(TerminalKey.Enter, TerminalModifiers.None);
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

    [Fact]
    public void Font_size_is_the_console_text_size_from_settings_and_scales_the_line_height()
    {
        Assert.Equal(13, _sut.FontSize);
        Assert.Equal(17, _sut.LineHeight);

        _h.Settings.Update(_h.Settings.Current with { Terminals = _h.Settings.Current.Terminals with { ConsoleFontSize = 26 } });

        Assert.Equal(26, _sut.FontSize);
        Assert.Equal(34, _sut.LineHeight);
    }

    private void UseSsh(SshAuth auth = SshAuth.Password)
    {
        _sut.Settings.Kind = TransportKind.Ssh;
        _sut.Settings.SshHost = "pi.local";
        _sut.Settings.SshUser = "pi";
        _sut.Settings.SshAuthMode = auth;
    }

    [Fact]
    public async Task Ssh_connect_asks_for_the_password_every_time_and_does_not_keep_it()
    {
        UseSsh();
        _login.Answer = "hunter2";

        await ConnectAsync();
        await _sut.DisconnectCommand.ExecuteAsync(null);
        _login.Answer = "second";
        await ConnectAsync();

        Assert.Equal(new[] { ("pi.local", 22, "pi", false), ("pi.local", 22, "pi", false) }, _login.Asked);
        Assert.Equal(new[] { "hunter2", "second" }, _h.Factory.Requests.Select(r => r.Credentials!.Password));
        Assert.DoesNotContain("hunter2", JsonSerializer.Serialize(_h.Settings.Current));
    }

    [Fact]
    public async Task Ssh_key_login_asks_for_the_passphrase()
    {
        UseSsh(SshAuth.KeyFile);
        _login.Answer = "open sesame";
        await ConnectAsync();
        Assert.True(_login.Asked[0].Passphrase);
        Assert.Equal("open sesame", _h.Factory.Requests[0].Credentials!.Passphrase);
    }

    [Fact]
    public async Task Cancelling_the_password_prompt_does_not_connect()
    {
        UseSsh();
        _login.Answer = null;
        await _sut.ConnectCommand.ExecuteAsync(null);
        Assert.Empty(_h.Factory.Requests);
        Assert.Equal(TransportState.Disconnected, _sut.Session.State);
    }

    [Fact]
    public async Task Non_ssh_connections_pass_no_credentials()
    {
        await ConnectAsync();
        Assert.Null(_h.Factory.Requests[0].Credentials);
        Assert.Empty(_login.Asked);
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

    [Fact]
    public async Task Resizing_the_screen_tells_the_device_and_the_document()
    {
        var t = await ConnectAsync();
        await _sut.ResizeScreenAsync(100, 40);
        Assert.Equal(new[] { (100, 40) }, t.Resized);
        Assert.Equal(100, _sut.Document.ScreenColumns);
        Assert.Equal(40, _sut.Document.ScreenRows);
    }

    [Fact]
    public async Task An_ssh_connection_starts_with_the_size_of_the_screen()
    {
        UseSsh();
        await _sut.ResizeScreenAsync(100, 40);
        await ConnectAsync();
        var options = Assert.IsType<SshOptions>(_h.Factory.Requests[0].Options);
        Assert.Equal((100, 40), (options.Columns, options.Rows));
    }

    [Fact]
    public async Task Arrow_keys_follow_the_application_cursor_mode_the_device_asked_for()
    {
        var t = await ConnectAsync();
        await _sut.SendKeyAsync(TerminalKey.Up, TerminalModifiers.None);
        t.Raise(B("\e[?1h"));
        _sut.Session.Flush();
        await _sut.SendKeyAsync(TerminalKey.Up, TerminalModifiers.None);
        Assert.Equal(new[] { B("\e[A"), B("\eOA") }, t.Sent);
    }
}
