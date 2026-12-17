using CatToolBox.Core.Abstractions;
using CatToolBox.Core.Calendar;

namespace CatToolBox.App.ViewModels.Riserbot;

/// <summary>
/// Fetches the calendars at startup and then every N minutes while an account is linked. It looks at the clock every
/// 15 seconds, so a changed interval applies without a restart.
/// </summary>
public sealed class CalendarScheduler(CalendarSyncService sync, ISettingsService settings, TimeProvider clock) : IDisposable
{
    private readonly CancellationTokenSource _stop = new();
    private DateTimeOffset? _last;

    public void Start() => _ = Task.Run(LoopAsync);

    public void Dispose() => _stop.Cancel();

    public async Task TickAsync()
    {
        if (!sync.AnyLinked)
            return;
        var now = clock.GetUtcNow();
        if (_last is { } last && now - last < TimeSpan.FromMinutes(settings.Current.Calendar.SyncIntervalMinutes))
            return;
        _last = now;
        await sync.SyncAsync(_stop.Token);
    }

    private async Task LoopAsync()
    {
        using var timer = new PeriodicTimer(TimeSpan.FromSeconds(15), clock);
        try
        {
            do
            {
                await TickAsync();
            } while (await timer.WaitForNextTickAsync(_stop.Token));
        }
        catch (OperationCanceledException) { }
    }
}
