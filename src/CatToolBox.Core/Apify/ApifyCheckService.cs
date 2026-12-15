namespace CatToolBox.Core.Apify;

public enum MissingField { None, Token, SourceId, Keyword }

public enum CheckOutcome { Done, NoRuns, Busy, Incomplete, ApiError, NetworkError, Timeout, Failed }

public sealed record CheckResult(
    CheckOutcome Outcome,
    IReadOnlyList<ApifyPost> NewMatches,
    bool IsFirstSync = false,
    int Runs = 0,
    int Total = 0,
    int Fresh = 0,
    MissingField Missing = MissingField.None,
    Exception? Error = null);

/// <summary>
/// One check of the Apify source.
///
/// Flow of <see cref="CheckAsync"/>:
///   1. Another check running? → Busy. A required setting missing? → Incomplete (no request is made).
///   2. Ask for the dataset ids of the recent successful runs (none → NoRuns).
///   3. Download EVERY dataset first. If any download fails nothing is recorded, so no post is ever
///      marked "seen" without having been matched.
///   4. Mark each post seen; match the new ones; add the matches oldest first (newest ends on top); save.
/// Failures become an outcome; only cancellation throws.
/// 一次檢查：先抓完所有 dataset，全部成功才記錄「看過」。
/// </summary>
public sealed class ApifyCheckService(IApifyClient client, IApifySettingsStore settings, IPostStore store, TimeProvider clock)
{
    private readonly SemaphoreSlim _gate = new(1, 1);

    public MissingField Validate()
    {
        var current = settings.Current;
        if (string.IsNullOrWhiteSpace(settings.Token))
            return MissingField.Token;
        if (string.IsNullOrWhiteSpace(current.SourceId))
            return MissingField.SourceId;
        return KeywordMatcher.Clean(current.Keywords).Count == 0 ? MissingField.Keyword : MissingField.None;
    }

    // No ConfigureAwait(false): the store is updated on the caller's context.
    public async Task<CheckResult> CheckAsync(CancellationToken ct)
    {
        // 1
        if (!await _gate.WaitAsync(0, ct))
            return new(CheckOutcome.Busy, []);
        try
        {
            var missing = Validate();
            return missing != MissingField.None
                ? new(CheckOutcome.Incomplete, [], Missing: missing)
                : await RunAsync(ct);
        }
        catch (OperationCanceledException) when (ct.IsCancellationRequested)
        {
            throw;
        }
        catch (ApifyException ex) { return new(CheckOutcome.ApiError, [], Error: ex); }
        catch (HttpRequestException ex) { return new(CheckOutcome.NetworkError, [], Error: ex); }
        catch (OperationCanceledException ex) { return new(CheckOutcome.Timeout, [], Error: ex); }
        catch (Exception ex) { return new(CheckOutcome.Failed, [], Error: ex); }
        finally
        {
            _gate.Release();
        }
    }

    private async Task<CheckResult> RunAsync(CancellationToken ct)
    {
        var current = settings.Current.Normalize();
        var token = settings.Token.Trim();

        // 2
        var datasets = await client.GetDatasetIdsAsync(token, current.SourceKind, current.SourceId, current.RunsToCheck, ct);
        if (datasets.Count == 0)
            return new(CheckOutcome.NoRuns, []);

        // 3
        var posts = new List<ApifyPost>();
        foreach (var dataset in datasets)
        {
            var items = await client.GetItemsAsync(token, dataset, ct);
            posts.AddRange(items.Select(PostParser.FromApifyItem).OfType<ApifyPost>());
        }

        // 4
        var matcher = new KeywordMatcher(current.Keywords, current.ExcludeKeywords);
        var isFirstSync = store.IsEmpty;
        var fresh = 0;
        var matches = new List<ApifyPost>();
        foreach (var post in posts)
        {
            if (!store.MarkSeen(post.Id))
                continue;
            fresh++;
            if (matcher.FindMatch(post.Caption) is { } keyword)
                matches.Add(post with { MatchedKeyword = keyword, FoundAt = clock.GetLocalNow().DateTime });
        }

        matches = [.. matches.OrderBy(p => p.PostedAt ?? DateTimeOffset.MinValue)];
        foreach (var post in matches)
            store.AddMatch(post);
        store.Save();

        return new(CheckOutcome.Done, matches, isFirstSync, datasets.Count, posts.Count, fresh);
    }
}
