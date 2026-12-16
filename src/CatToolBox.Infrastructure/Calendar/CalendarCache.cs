using Microsoft.Extensions.Logging;
using CatToolBox.Core.Abstractions;
using CatToolBox.Core.Calendar;
using CatToolBox.Infrastructure.Apify;

namespace CatToolBox.Infrastructure.Calendar;

/// <summary>calendar\events.json under the data root, so a restarted app can push before its first fetch.</summary>
public sealed class CalendarCache(IAppPaths paths, TimeProvider clock, ILogger<CalendarCache> logger) : ICalendarCache
{
    private readonly string _path = Path.Combine(paths.Root, "calendar", "events.json");
    private bool _canWrite = true;

    public CalendarCacheData? Load()
    {
        var data = JsonFile.Read<CalendarCacheData>(_path, clock, logger, out _canWrite);
        return data?.Events is null || data.Events.Values.Any(list => list is null || list.Any(e => e is null)) ? null : data;
    }

    public void Save(CalendarCacheData data)
    {
        if (_canWrite)
            JsonFile.Write(_path, data, logger);
    }
}
