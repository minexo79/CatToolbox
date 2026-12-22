using System.Net;
using System.Net.Http.Headers;
using System.Text;
using System.Xml.Linq;
using CatToolBox.Core.Calendar;

namespace CatToolBox.Infrastructure.Calendar;

/// <summary>A calendar found on a CalDAV server.</summary>
public sealed record CalDavCalendarInfo(string Url, string Name);

/// <summary>
/// The few WebDAV / CalDAV requests the calendar sync needs, for one account (Basic authentication over https).
/// Redirects are followed by hand and only inside the same host, so the password never goes anywhere else.
/// A 401 or 403 becomes <see cref="CalendarLoginRequiredException"/>; anything else that is not a success is an <see cref="HttpRequestException"/>.
/// </summary>
internal sealed class CalDavClient(HttpClient http, string username, string password)
{
    internal static readonly XNamespace D = "DAV:";
    internal static readonly XNamespace C = "urn:ietf:params:xml:ns:caldav";
    private const int MaxRedirects = 5;
    private const long MaxResponseBytes = 16 * 1024 * 1024;

    /// <summary>The calendars a server address leads to: the address may be a calendar, a calendar home, a principal or the server root.</summary>
    public async Task<IReadOnlyList<CalDavCalendarInfo>> DiscoverAsync(Uri start, CancellationToken ct)
    {
        const string first = """
            <d:propfind xmlns:d="DAV:" xmlns:c="urn:ietf:params:xml:ns:caldav"><d:prop>
              <d:resourcetype/><d:displayname/><d:current-user-principal/><c:calendar-home-set/>
            </d:prop></d:propfind>
            """;
        var root = Responses(await SendAsync("PROPFIND", start, 0, first, ct)).FirstOrDefault();
        if (root is null)
            return [];
        if (IsCalendar(root))
            return [Info(root, start)];

        var home = Href(root, C + "calendar-home-set");
        if (home is null && Href(root, D + "current-user-principal") is { } principal)
        {
            const string second = """<d:propfind xmlns:d="DAV:" xmlns:c="urn:ietf:params:xml:ns:caldav"><d:prop><c:calendar-home-set/></d:prop></d:propfind>""";
            var response = Responses(await SendAsync("PROPFIND", new Uri(start, principal), 0, second, ct)).FirstOrDefault();
            home = response is null ? null : Href(response, C + "calendar-home-set");
        }
        if (home is null)
            return [];

        var homeUrl = new Uri(start, home);
        const string list = """
            <d:propfind xmlns:d="DAV:" xmlns:c="urn:ietf:params:xml:ns:caldav"><d:prop>
              <d:resourcetype/><d:displayname/><c:supported-calendar-component-set/>
            </d:prop></d:propfind>
            """;
        return [.. Responses(await SendAsync("PROPFIND", homeUrl, 1, list, ct))
            .Where(r => IsCalendar(r) && SupportsEvents(r))
            .Select(r => Info(r, homeUrl))
            .Where(c => SameHost(c.Url, start))];
    }

    /// <summary>The <c>calendar-data</c> of every VEVENT object in <paramref name="calendar"/> that may overlap [from, to).</summary>
    public async Task<IReadOnlyList<string>> QueryAsync(Uri calendar, DateTimeOffset from, DateTimeOffset to, CancellationToken ct)
    {
        string Stamp(DateTimeOffset t) => t.UtcDateTime.ToString("yyyyMMdd'T'HHmmss'Z'", System.Globalization.CultureInfo.InvariantCulture);
        var body = $"""
            <c:calendar-query xmlns:d="DAV:" xmlns:c="urn:ietf:params:xml:ns:caldav">
              <d:prop><c:calendar-data/></d:prop>
              <c:filter><c:comp-filter name="VCALENDAR"><c:comp-filter name="VEVENT">
                <c:time-range start="{Stamp(from)}" end="{Stamp(to)}"/>
              </c:comp-filter></c:comp-filter></c:filter>
            </c:calendar-query>
            """;
        return [.. Responses(await SendAsync("REPORT", calendar, 1, body, ct))
            .Select(r => r.Descendants(C + "calendar-data").FirstOrDefault()?.Value)
            .Where(v => !string.IsNullOrWhiteSpace(v))
            .Select(v => v!)];
    }

    private async Task<XDocument> SendAsync(string method, Uri url, int depth, string body, CancellationToken ct)
    {
        for (var hop = 0; hop <= MaxRedirects; hop++)
        {
            using var request = new HttpRequestMessage(new HttpMethod(method), url)
            {
                Content = new StringContent(body, Encoding.UTF8, "application/xml"),
            };
            request.Headers.Authorization = new AuthenticationHeaderValue("Basic", Convert.ToBase64String(Encoding.UTF8.GetBytes($"{username}:{password}")));
            request.Headers.Add("Depth", depth.ToString());
            using var response = await http.SendAsync(request, HttpCompletionOption.ResponseHeadersRead, ct);

            if (response.StatusCode is HttpStatusCode.Unauthorized or HttpStatusCode.Forbidden)
                throw new CalendarLoginRequiredException();
            if ((int)response.StatusCode is 301 or 302 or 303 or 307 or 308 && response.Headers.Location is { } location)
            {
                var next = new Uri(url, location);
                if (next.Scheme != Uri.UriSchemeHttps || !string.Equals(next.Host, url.Host, StringComparison.OrdinalIgnoreCase))
                    throw new HttpRequestException("CalDAV redirect to another host refused");
                url = next;
                continue;
            }
            if ((int)response.StatusCode != 207)
                throw new HttpRequestException($"CalDAV {method} returned {(int)response.StatusCode}", null, response.StatusCode);
            if (response.Content.Headers.ContentLength > MaxResponseBytes)
                throw new HttpRequestException("CalDAV response too large");
            await using var stream = await response.Content.ReadAsStreamAsync(ct);
            using var limited = new MemoryStream();
            await stream.CopyToAsync(limited, ct);
            if (limited.Length > MaxResponseBytes)
                throw new HttpRequestException("CalDAV response too large");
            limited.Position = 0;
            return XDocument.Load(limited);   // DTD processing is off by default for XDocument.Load(Stream)
        }
        throw new HttpRequestException("CalDAV: too many redirects");
    }

    private static IEnumerable<XElement> Responses(XDocument doc) => doc.Descendants(D + "response");

    private static bool IsCalendar(XElement response) =>
        response.Descendants(D + "resourcetype").Any(t => t.Element(C + "calendar") is not null);

    private static bool SupportsEvents(XElement response)
    {
        var set = response.Descendants(C + "supported-calendar-component-set").FirstOrDefault();
        return set is null || !set.Elements().Any() || set.Elements(C + "comp").Any(c => string.Equals((string?)c.Attribute("name"), "VEVENT", StringComparison.OrdinalIgnoreCase));
    }

    private static string? Href(XElement response, XName property) =>
        response.Descendants(property).FirstOrDefault()?.Element(D + "href")?.Value.Trim() is { Length: > 0 } href ? href : null;

    private static CalDavCalendarInfo Info(XElement response, Uri baseUrl)
    {
        var href = response.Element(D + "href")?.Value.Trim() ?? "";
        var url = new Uri(baseUrl, href);
        var name = response.Descendants(D + "displayname").FirstOrDefault()?.Value.Trim();
        return new(url.AbsoluteUri, string.IsNullOrEmpty(name) ? url.Segments.LastOrDefault(s => s != "/")?.Trim('/') ?? url.Host : name);
    }

    private static bool SameHost(string url, Uri start) =>
        Uri.TryCreate(url, UriKind.Absolute, out var u) && u.Scheme == Uri.UriSchemeHttps && string.Equals(u.Host, start.Host, StringComparison.OrdinalIgnoreCase);
}
