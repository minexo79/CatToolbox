namespace CatToolBox.Core.Calendar;

/// <summary>
/// One CalDAV account: a server, a login and the calendars to read. The password is not here; it is stored encrypted
/// under <see cref="PasswordSecretName"/>. <see cref="Calendars"/> are absolute calendar URLs found when the account was added.
/// </summary>
public sealed record CalDavAccount
{
    public string Id { get; init; } = Guid.NewGuid().ToString("N");
    public string Name { get; init; } = "";
    public string ServerUrl { get; init; } = "";
    public string Username { get; init; } = "";
    public IReadOnlyList<string> Calendars { get; init; } = [];

    public string PasswordSecretName => PasswordSecretNameFor(Id);
    public static string PasswordSecretNameFor(string id) => $"caldav-{id}-password";

    /// <summary>Only an https address with a host is accepted; credentials are never sent in clear.</summary>
    public static bool IsValidUrl(string? url) =>
        Uri.TryCreate(url?.Trim(), UriKind.Absolute, out var uri) && uri.Scheme == Uri.UriSchemeHttps && uri.Host.Length > 0 && uri.UserInfo.Length == 0;

    public CalDavAccount Normalize() => this with
    {
        Name = Name?.Trim() ?? "",
        ServerUrl = ServerUrl?.Trim() ?? "",
        Username = Username?.Trim() ?? "",
        Calendars = [.. (Calendars ?? []).Where(IsValidUrl).Distinct()],
    };
}

/// <summary>The <c>Calendar</c> section of settings.json. The Google client secret, CalDAV passwords and all tokens are stored encrypted on their own.</summary>
public sealed record CalendarSettings
{
    public static IReadOnlyList<int> Intervals { get; } = [1, 5, 10, 15];

    public string GoogleClientId { get; init; } = "";
    public string OutlookClientId { get; init; } = "";
    public int SyncIntervalMinutes { get; init; } = 5;

    /// <summary>Any number of CalDAV accounts.</summary>
    public IReadOnlyList<CalDavAccount> CalDavAccounts { get; init; } = [];

    public CalendarSettings Normalize() => this with
    {
        GoogleClientId = GoogleClientId?.Trim() ?? "",
        OutlookClientId = OutlookClientId?.Trim() ?? "",
        SyncIntervalMinutes = Intervals.Contains(SyncIntervalMinutes) ? SyncIntervalMinutes : 5,
        CalDavAccounts = [.. (CalDavAccounts ?? [])
            .Where(a => a is not null && a.Id?.Length > 0 && CalDavAccount.IsValidUrl(a.ServerUrl))
            .Select(a => a.Normalize())
            .DistinctBy(a => a.Id)],
    };
}
