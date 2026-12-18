using System.Text.RegularExpressions;

namespace CatToolBox.Core.Riserbot;

/// <summary>
/// The RiserBot connection settings (the <c>Riserbot</c> section of settings.json). The token is not here; it is stored
/// encrypted on its own. The connection is off by default: the channel is not encrypted and can shut the PC down.
/// 連線預設關閉：通道未加密，且能遠端關機、送按鍵。
/// </summary>
public sealed partial record RiserbotSettings
{
    public const string DefaultHost = "riserbot.local";
    public const int DefaultPort = 8000;
    /// <summary>The port of swupdate's web server on the Pi (the firmware update tab).</summary>
    public const int DefaultSwUpdatePort = 8080;

    public bool Enabled { get; init; }
    public string Host { get; init; } = DefaultHost;
    public int Port { get; init; } = DefaultPort;
    public int SwUpdatePort { get; init; } = DefaultSwUpdatePort;

    public RiserbotSettings Normalize() => this with
    {
        Host = string.IsNullOrWhiteSpace(Host) ? DefaultHost : Host.Trim(),
        Port = Math.Clamp(Port, 1, 65535),
        SwUpdatePort = Math.Clamp(SwUpdatePort, 1, 65535),
    };

    /// <summary>8–63 printable ASCII characters, no spaces (agent.schema.json).</summary>
    public static bool IsValidToken(string? token) => token is not null && TokenPattern().IsMatch(token);

    /// <summary>The agent endpoint, or null when the host cannot form one.</summary>
    public Uri? AgentUri =>
        Uri.CheckHostName(Host) != UriHostNameType.Unknown
        && Uri.TryCreate($"ws://{Host}:{Port}/ws/agent", UriKind.Absolute, out var uri) ? uri : null;

    [GeneratedRegex("^[!-~]{8,63}$")]
    private static partial Regex TokenPattern();
}
