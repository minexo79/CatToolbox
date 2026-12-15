using System.Net;
using CatToolBox.App.Localization;
using CatToolBox.Core.Apify;

namespace CatToolBox.App.Apify;

/// <summary>
/// Runs one check and reports it. Used by the "check now" button, the tray menu and the scheduler.
///
/// Flow: status "checking" → ApifyCheckService → status line + log line → (success) toast.
/// The status is kept as "how to write it", so it follows a language switch. Never throws except for cancellation.
/// <see cref="Changed"/> may be raised on a background thread.
/// </summary>
public sealed class ApifyCoordinator(
    ApifyCheckService service, IApifySettingsStore settings, ApifyNotifier notifier, ActivityLog log, TimeProvider clock)
{
    private Func<string> _status = () => Translator.Instance.Get("Apify.Status.Ready");
    private int _running;

    public string Status => _status();
    public DateTimeOffset? LastCheck { get; private set; }
    public bool IsChecking => _running != 0;
    public event EventHandler? Changed;

    public MissingField Validate() => service.Validate();

    /// <summary>Puts the missing setting in the status line.</summary>
    public void ReportMissing(MissingField missing)
    {
        var sourceKind = settings.Current.SourceKind;
        SetStatus(() => Translator.Instance.Get("Apify.Status.Incomplete", FieldName(missing, sourceKind)));
    }

    public async Task RunAsync(CancellationToken ct = default)
    {
        if (Interlocked.Exchange(ref _running, 1) != 0)
            return;
        var previous = _status;
        try
        {
            SetStatus(() => Translator.Instance.Get("Apify.Status.Checking"));
            Report(await service.CheckAsync(ct), previous);
        }
        catch (OperationCanceledException) when (ct.IsCancellationRequested)
        {
            _status = previous;
            throw;
        }
        catch (Exception ex)   // e.g. the toast library failing: a check must never end the app or the timer
        {
            Fail("Apify.Status.CheckFailed", "Apify.Log.CheckFailed", ex.Message);
        }
        finally
        {
            _running = 0;
            Changed?.Invoke(this, EventArgs.Empty);
        }
    }

    private void Report(CheckResult result, Func<string> previous)
    {
        var t = Translator.Instance;
        switch (result.Outcome)
        {
            case CheckOutcome.Done:
                var found = result.NewMatches.Count;
                LastCheck = clock.GetLocalNow();
                SetStatus(found > 0
                    ? () => Translator.Instance.Get("Apify.Status.Found", found)
                    : () => Translator.Instance.Get("Apify.Status.NoNew"));
                log.Add(t.Get("Apify.Log.Checked", result.Runs, result.Total, result.Fresh, found));
                notifier.Notify(result);
                break;
            case CheckOutcome.NoRuns:
                SetStatus(() => Translator.Instance.Get("Apify.Status.NoRuns"));
                log.Add(t.Get("Apify.Log.NoRuns"));
                break;
            case CheckOutcome.Busy:
                _status = previous;
                break;
            case CheckOutcome.Incomplete:
                ReportMissing(result.Missing);
                log.Add(Status);
                break;
            case CheckOutcome.ApiError:
                Fail("Apify.Status.ApifyError", "Apify.Log.ApifyError", Describe((ApifyException)result.Error!));
                break;
            case CheckOutcome.NetworkError:
                Fail("Apify.Status.NetworkError", "Apify.Log.NetworkError",
                    result.Error!.InnerException?.Message ?? result.Error.Message);
                break;
            case CheckOutcome.Timeout:
                Fail("Apify.Status.Timeout", "Apify.Log.Timeout");
                break;
            default:
                Fail("Apify.Status.CheckFailed", "Apify.Log.CheckFailed", result.Error?.Message ?? "");
                break;
        }
    }

    private void Fail(string statusKey, string logKey, params object[] args)
    {
        SetStatus(() => Translator.Instance.Get(statusKey));
        log.Add(Translator.Instance.Get(logKey, args));
    }

    private void SetStatus(Func<string> status)
    {
        _status = status;
        Changed?.Invoke(this, EventArgs.Empty);
    }

    private static string FieldName(MissingField missing, ApifySourceKind kind) => Translator.Instance.Get(missing switch
    {
        MissingField.Token => "Apify.Field.Token",
        MissingField.SourceId => kind == ApifySourceKind.Task ? "Apify.Field.TaskId" : "Apify.Field.ActorId",
        _ => "Apify.Field.NeedKeyword",
    });

    private static string Describe(ApifyException error)
    {
        var t = Translator.Instance;
        var hint = error.Status switch
        {
            HttpStatusCode.Unauthorized => t.Get("Apify.Error.Token"),
            HttpStatusCode.Forbidden => t.Get("Apify.Error.Forbidden"),
            HttpStatusCode.NotFound => t.Get("Apify.Error.NotFound"),
            HttpStatusCode.TooManyRequests => t.Get("Apify.Error.TooMany"),
            _ => $"HTTP {(int)error.Status}",
        };
        return string.IsNullOrEmpty(error.ApiMessage) ? hint : t.Get("Apify.Error.WithDetail", hint, error.ApiMessage);
    }
}
