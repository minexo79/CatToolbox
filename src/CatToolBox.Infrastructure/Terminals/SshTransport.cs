using System.Security.Cryptography;
using CatToolBox.Core.Terminals;
using Microsoft.Extensions.Logging;
using Renci.SshNet;
using Renci.SshNet.Common;

namespace CatToolBox.Infrastructure.Terminals;

/// <summary>
/// An SSH shell. The host key is checked against the trusted list before anything is sent; a changed key is refused unless the user trusts it as well.
/// Only host, port, user and the outcome are logged — never passwords, passphrases or session data.
/// </summary>
public sealed class SshTransport : TransportBase
{
    private readonly SshOptions _options;
    private readonly SshCredentials? _credentials;
    private readonly IKnownHostsStore _knownHosts;
    private readonly IHostKeyPrompt _prompt;
    private readonly ILogger<SshTransport> _logger;
    private SshClient? _client;
    private ShellStream? _shell;

    public SshTransport(SshOptions options, SshCredentials? credentials, IKnownHostsStore knownHosts, IHostKeyPrompt prompt, ILogger<SshTransport> logger)
    {
        _options = options;
        _credentials = credentials;
        _knownHosts = knownHosts;
        _prompt = prompt;
        _logger = logger;
    }

    /// <summary>Returns null when the key may be used, otherwise the error key to report.</summary>
    internal static async Task<string?> CheckHostKeyAsync(string host, int port, string fingerprint, IKnownHostsStore store, IHostKeyPrompt prompt)
    {
        var trusted = store.Find(host, port);
        var decision = HostKeyPolicy.Decide(trusted, fingerprint);
        if (decision == HostKeyDecision.Accept) return null;

        if (!await prompt.ConfirmAsync(host, port, fingerprint, trusted).ConfigureAwait(false))
            return decision == HostKeyDecision.AskChanged ? "Terminal.Error.HostKeyChanged" : "Terminal.Error.HostKeyRejected";
        store.Trust(host, port, fingerprint);
        return null;
    }

    public override async Task ConnectAsync(CancellationToken ct)
    {
        if (string.IsNullOrWhiteSpace(_options.Host) || string.IsNullOrWhiteSpace(_options.User) || _options.Port is < 1 or > 65_535)
        {
            SetState(TransportState.Failed, "Terminal.Error.InvalidAddress");
            return;
        }

        await DisconnectAsync().ConfigureAwait(false);
        SetState(TransportState.Connecting);

        var host = _options.Host.Trim();
        string? hostKeyError = null;
        Task<string?>? keyCheck = null;
        var asked = false;
        SshClient? client = null;
        try
        {
            ConnectionInfo info;
            try { info = BuildConnectionInfo(host); }
            catch (Exception ex) when (ex is IOException or SshException or ArgumentException or UnauthorizedAccessException)
            {
                // The key file is read here, before anything goes on the wire.
                _logger.LogWarning("SSH key file for {Host}:{Port} as {User} could not be used ({Error})", host, _options.Port, _options.User, ex.GetType().Name);
                SetState(TransportState.Failed, "Terminal.Error.KeyFileInvalid");
                return;
            }

            client = new SshClient(info);
            client.HostKeyReceived += (_, e) =>
            {
                var fingerprint = "SHA256:" + Convert.ToBase64String(SHA256.HashData(e.HostKey)).TrimEnd('=');
                asked = !_knownHosts.Find(host, _options.Port).Contains(fingerprint);
                keyCheck = CheckHostKeyAsync(host, _options.Port, fingerprint, _knownHosts, _prompt);
                hostKeyError = keyCheck.GetAwaiter().GetResult();
                e.CanTrust = hostKeyError is null;
            };
            client.ErrorOccurred += (_, _) => Lose("Terminal.Error.Closed");

            await Task.Run(client.Connect, ct).ConfigureAwait(false);
            var shell = client.CreateShellStream("xterm", (uint)_options.Columns, (uint)_options.Rows, 0, 0, 4096);
            shell.DataReceived += (_, e) => RaiseData(e.Data);
            shell.Closed += (_, _) => Lose("Terminal.Error.Closed");
            _client = client;
            _shell = shell;
        }
        catch (OperationCanceledException)
        {
            client?.Dispose();
            SetState(TransportState.Disconnected);
            return;
        }
        catch (Exception ex)
        {
            client?.Dispose();
            if (keyCheck is not null) hostKeyError = await keyCheck.ConfigureAwait(false);   // the question may still be on screen
            if (asked && hostKeyError is null && ex is not SshAuthenticationException && !ct.IsCancellationRequested)
            {
                // The handshake times out while the user reads the host key question. The key is trusted now, so this attempt will not ask.
                await ConnectAsync(ct).ConfigureAwait(false);
                return;
            }

            var key = hostKeyError ?? Classify(ex);
            _logger.LogWarning("SSH to {Host}:{Port} as {User} failed: {ErrorKey} ({Error})", host, _options.Port, _options.User, key, ex.GetType().Name);
            SetState(TransportState.Failed, key);
            return;
        }

        _logger.LogInformation("SSH to {Host}:{Port} as {User} connected", host, _options.Port, _options.User);
        SetState(TransportState.Connected);
    }

    public Task ResizeAsync(int columns, int rows)
    {
        try
        {
            _shell?.ChangeWindowSize((uint)Math.Clamp(columns, 1, 1000), (uint)Math.Clamp(rows, 1, 1000), 0, 0);
        }
        catch (Exception ex) when (ex is ObjectDisposedException or Renci.SshNet.Common.SshException or InvalidOperationException)
        {
            // the connection is going away; its state change tells the user
        }

        return Task.CompletedTask;
    }

    private ConnectionInfo BuildConnectionInfo(string host)
    {
        var user = _options.User.Trim();
        AuthenticationMethod[] methods;
        if (_options.Auth == SshAuth.KeyFile)
        {
            var key = string.IsNullOrEmpty(_credentials?.Passphrase)
                ? new PrivateKeyFile(_options.KeyFilePath)
                : new PrivateKeyFile(_options.KeyFilePath, _credentials.Passphrase);
            methods = [new PrivateKeyAuthenticationMethod(user, key)];
        }
        else
        {
            var password = _credentials?.Password ?? "";
            var interactive = new KeyboardInteractiveAuthenticationMethod(user);
            interactive.AuthenticationPrompt += (_, e) =>
            {
                foreach (var prompt in e.Prompts) prompt.Response = password;
            };
            methods = [new PasswordAuthenticationMethod(user, password), interactive];
        }

        return new ConnectionInfo(host, _options.Port, user, methods) { Timeout = TimeSpan.FromSeconds(15) };
    }

    private static string Classify(Exception ex) =>
        ex is SshAuthenticationException ? "Terminal.Error.AuthFailed" : "Terminal.Error.ConnectFailed";

    private void Lose(string errorKey)
    {
        if (_client is null) return;
        Release();
        SetState(TransportState.Disconnected, errorKey);
    }

    public override Task SendAsync(ReadOnlyMemory<byte> data, CancellationToken ct)
    {
        EnsureConnected();
        var shell = _shell ?? throw new InvalidOperationException("The transport is not connected.");
        try
        {
            shell.Write(data.ToArray(), 0, data.Length);
            shell.Flush();
        }
        catch (Exception ex) when (ex is SshException or IOException or ObjectDisposedException or InvalidOperationException)
        {
            Lose("Terminal.Error.Closed");
        }

        return Task.CompletedTask;
    }

    public override Task DisconnectAsync()
    {
        Release();
        SetState(TransportState.Disconnected);
        return Task.CompletedTask;
    }

    private void Release()
    {
        var shell = Interlocked.Exchange(ref _shell, null);
        var client = Interlocked.Exchange(ref _client, null);
        try { shell?.Dispose(); } catch (Exception) { }
        try { client?.Dispose(); } catch (Exception) { }
    }
}
