using System.Collections.Concurrent;
using CatToolBox.Core.Terminals;

namespace CatToolBox.Infrastructure.Tests.Terminals;

/// <summary>Records everything a transport raises so tests can wait for it.</summary>
internal sealed class TransportProbe
{
    public ConcurrentQueue<byte[]> Packets { get; } = new();
    public ConcurrentQueue<TransportStateChange> Changes { get; } = new();

    public TransportProbe(ITransport transport)
    {
        transport.DataReceived += d => Packets.Enqueue(d.ToArray());
        transport.StateChanged += c => Changes.Enqueue(c);
    }

    public string Text => System.Text.Encoding.UTF8.GetString(Packets.SelectMany(p => p).ToArray());

    public static async Task<bool> UntilAsync(Func<bool> condition, int timeoutMs = 5000)
    {
        var end = Environment.TickCount64 + timeoutMs;
        while (Environment.TickCount64 < end)
        {
            if (condition()) return true;
            await Task.Delay(10);
        }

        return condition();
    }
}
