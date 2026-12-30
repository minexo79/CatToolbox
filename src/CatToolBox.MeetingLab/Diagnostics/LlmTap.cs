using System.Diagnostics;
using CatToolBox.Core.Meetings;

namespace CatToolBox.MeetingLab.Diagnostics;

/// <summary>One request to the language model. API keys are not part of it.</summary>
public sealed record LlmCall(DateTime At, string Model, TimeSpan Took, string System, string User, string Reply, string Error);

/// <summary>Records every request and reply, and lets the lab change the instructions and the waiting time.</summary>
public sealed class TapLlms(ILlmClientFactory inner) : ILlmClientFactory
{
    private readonly List<LlmCall> _calls = [];

    /// <summary>Sent instead of the built-in instructions when not empty.</summary>
    public string SystemOverride { get; set; } = "";

    public TimeSpan Timeout { get; set; } = TimeSpan.FromSeconds(100);

    public IReadOnlyList<LlmCall> Calls { get { lock (_calls) return [.. _calls]; } }

    public ILlmClient? Create(MeetingSettings settings) =>
        inner.Create(settings) is { } client ? new Tap(this, client, settings.Models.GetValueOrDefault(settings.Provider, "")) : null;

    public ILlmClient? CreateForListing(MeetingSettings settings) => inner.CreateForListing(settings);

    private sealed class Tap(TapLlms owner, ILlmClient client, string model) : ILlmClient
    {
        public Task<IReadOnlyList<string>> ListModelsAsync(CancellationToken ct) => client.ListModelsAsync(ct);

        public async Task<string> CompleteAsync(string system, string user, CancellationToken ct)
        {
            if (owner.SystemOverride.Trim().Length > 0)
                system = owner.SystemOverride;
            var at = DateTime.Now;
            var watch = Stopwatch.StartNew();
            string reply = "", error = "";
            using var limit = CancellationTokenSource.CreateLinkedTokenSource(ct);
            limit.CancelAfter(owner.Timeout);
            try
            {
                return reply = await client.CompleteAsync(system, user, limit.Token);
            }
            catch (OperationCanceledException) when (!ct.IsCancellationRequested)
            {
                error = "timeout";
                throw new LlmException(error);
            }
            catch (Exception ex)
            {
                error = ex is LlmException l ? l.Message + (l.RetryAfter is { } wait ? $"（{wait.TotalSeconds:0} 秒後再試）" : "") : ex.GetType().Name;
                throw;
            }
            finally
            {
                lock (owner._calls)
                    owner._calls.Add(new(at, model, watch.Elapsed, system, user, reply, error));
            }
        }
    }
}
