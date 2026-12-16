using System.Text.Json.Nodes;
using CatToolBox.Core.Riserbot;

namespace CatToolBox.Riserbot;

/// <summary>Static facts about this PC (agent.schema.json <c>info</c>).</summary>
public sealed record PcInfo(string Name, string Cpu, string Gpu, string Os);

/// <summary>One sample (<c>status</c>). Rates are averages since the previous sample; MB/s = 1048576 bytes, GB = 1073741824.</summary>
public sealed record PcSample(double Cpu, double Gpu, double RamUsedGB, double RamTotalGB, double DiskUsedGB, double DiskTotalGB, double Down, double Up, int? CpuTemp = null, int? GpuTemp = null, int? CpuMHz = null);

/// <summary>Volume and brightness (<c>levels</c>); what cannot be read is 0.</summary>
public sealed record Levels(int Volume, int Brightness, bool Muted, int Mic, bool MicMuted);

public enum PowerAction { Shutdown, Sleep, Reboot, Logout, Lock }

/// <summary>Builds the messages the agent sends. Numbers the protocol would reject (NaN, negative) become 0.</summary>
public static class AgentMessages
{
    public const int MaxBytes = 4096;

    public static JsonObject Hello(string token, string version) =>
        new() { ["type"] = "hello", ["proto"] = 1, ["client"] = "riserbot-desktop", ["token"] = token, ["version"] = version };

    /// <param name="withClock">Adds <c>cpuMHz</c> when known. riserbotd versions that do not know the field reject the whole status.</param>
    public static JsonObject Status(PcSample s, bool withClock = false)
    {
        var o = StatusWithoutClock(s);
        if (withClock && s.CpuMHz is { } mhz)
            o["cpuMHz"] = mhz;
        return o;
    }

    private static JsonObject StatusWithoutClock(PcSample s) => new()
    {
        ["type"] = "status", ["cpu"] = Percent(s.Cpu), ["gpu"] = Percent(s.Gpu),
        ["ramUsedGB"] = Positive(s.RamUsedGB), ["ramTotalGB"] = Positive(s.RamTotalGB),
        ["diskUsedGB"] = Positive(s.DiskUsedGB), ["diskTotalGB"] = Positive(s.DiskTotalGB),
        ["down"] = Positive(s.Down), ["up"] = Positive(s.Up), ["cpuTemp"] = s.CpuTemp, ["gpuTemp"] = s.GpuTemp,
    };

    public static JsonObject Info(PcInfo i) => new()
    {
        ["type"] = "info", ["name"] = Text(i.Name, 64), ["cpu"] = Text(i.Cpu, 120), ["gpu"] = Text(i.Gpu, 120), ["os"] = Text(i.Os, 120),
    };

    public static JsonObject LevelsMessage(Levels l) => new()
    {
        ["type"] = "levels", ["volume"] = l.Volume, ["brightness"] = l.Brightness, ["muted"] = l.Muted, ["mic"] = l.Mic, ["micMuted"] = l.MicMuted,
    };

    public static JsonObject Catalog(IEnumerable<LauncherApp> apps) => new()
    {
        ["type"] = "launcher.catalog",
        ["apps"] = new JsonArray(apps.Select(a => (JsonNode)new JsonObject { ["id"] = a.Id, ["name"] = a.Name, ["icon"] = a.Icon }).ToArray()),
    };

    public static JsonObject LaunchResult(string id, string? error)
    {
        var o = new JsonObject { ["type"] = "app.launch.result", ["id"] = id, ["ok"] = error is null };
        if (error is not null)
            o["error"] = error;
        return o;
    }

    private static double Positive(double v) => double.IsFinite(v) && v > 0 ? Math.Round(v, 2) : 0;
    private static double Percent(double v) => Math.Min(100, Positive(v));

    /// <summary>Control characters become spaces, runs of spaces collapse, the length is capped without cutting a surrogate pair.</summary>
    public static string Text(string text, int max)
    {
        var clean = string.Join(' ', new string([.. text.Select(c => char.IsControl(c) ? ' ' : c)]).Split(' ', StringSplitOptions.RemoveEmptyEntries));
        if (clean.Length > max)
            clean = clean[..max];
        return clean.Length > 0 && char.IsHighSurrogate(clean[^1]) ? clean[..^1] : clean;
    }
}
