using Microsoft.Extensions.Logging;

namespace CatToolBox.App.Apify;

/// <summary>
/// What the post-alert tool did. It writes into the app log, which the log page and the log file both show.
/// Lines must never contain the token or post text.
/// </summary>
public sealed class ActivityLog(ILogger<ActivityLog> logger)
{
    public void Add(string line) => logger.LogInformation("{Activity}", line);
}
