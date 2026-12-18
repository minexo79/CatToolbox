using CatToolBox.App.Apify;
using CatToolBox.App.Localization;
using CatToolBox.App.Services;
using CatToolBox.Core.Abstractions;
using CatToolBox.Core.Updates;
using Microsoft.Extensions.Logging;

namespace CatToolBox.App.Updates;

/// <summary>
/// The automatic update check:
///   setting off → nothing, not even a request
///   a release newer than this app that the user was not told about yet → one notification, remembered by its tag;
///     clicking it opens the release page in the browser
///   up to date, failed (offline, rate limited) → nothing; the next round tries again
/// A failure is only logged: an update check must never bother the user.
/// </summary>
public sealed class UpdateNotifier(UpdateCheckService check, IToastService toast, IUrlOpener urls, ISettingsService settings, ILogger<UpdateNotifier> logger)
{
    public async Task CheckAsync(CancellationToken ct = default)
    {
        if (!settings.Current.CheckForUpdates)
            return;
        var result = await check.CheckAsync(ct);
        if (result.Status == UpdateStatus.Failed)
        {
            logger.LogInformation("The check for a new version did not work (offline, or GitHub did not answer)");
            return;
        }
        if (result.Release is not { } release || release.Version == settings.Current.LastNotifiedUpdate)
            return;

        settings.Update(settings.Current with { LastNotifiedUpdate = release.Version });
        var t = Translator.Instance;
        toast.Show(t.Get("Update.Notify.Title", release.Version), t.Get("Update.Notify.Text"), () => urls.Open(release.Url));
        logger.LogInformation("A new version is available: {Version}", release.Version);
    }
}

/// <summary>Runs <see cref="UpdateNotifier"/> a little after start-up (so it does not compete with it), then once a day.</summary>
public sealed class UpdateScheduler(UpdateNotifier notifier, TimeProvider time)
{
    public static readonly TimeSpan FirstDelay = TimeSpan.FromSeconds(15);
    public static readonly TimeSpan Interval = TimeSpan.FromHours(24);

    private readonly CancellationTokenSource _stop = new();

    public void Launch() => _ = Task.Run(() => RunAsync(_stop.Token));

    public async Task RunAsync(CancellationToken ct)
    {
        try
        {
            await Task.Delay(FirstDelay, time, ct);
            while (!ct.IsCancellationRequested)
            {
                await notifier.CheckAsync(ct);
                await Task.Delay(Interval, time, ct);
            }
        }
        catch (OperationCanceledException)
        {
        }
    }

    public void Stop() => _stop.Cancel();
}
