using Android.Content;
using Android.Provider;
using Nido.Core.Abstractions;

namespace Nido.App.Calendar;

/// <summary>
/// Lee los eventos de los calendarios del teléfono (<c>CalendarContract.Instances</c>, que ya
/// expande los eventos que se repiten). Sin el permiso de calendario devuelve una lista vacía.
/// </summary>
public sealed class AndroidCalendarReader : ICalendarReader
{
    private static readonly string[] Projection = ["title", "begin", "end", "allDay"];

    public async Task<IReadOnlyList<CalendarEvent>> GetEventsAsync(DateTimeOffset from, DateTimeOffset to, CancellationToken cancellationToken = default)
    {
        var status = await MainThread.InvokeOnMainThreadAsync(Permissions.CheckStatusAsync<Permissions.CalendarRead>);
        if (status != PermissionStatus.Granted)
        {
            return [];
        }

        return await Task.Run(() => Query(from, to), cancellationToken);
    }

    private static List<CalendarEvent> Query(DateTimeOffset from, DateTimeOffset to)
    {
        var resolver = Platform.AppContext.ContentResolver;
        var builder = CalendarContract.Instances.ContentUri?.BuildUpon();
        if (resolver is null || builder is null)
        {
            return [];
        }

        ContentUris.AppendId(builder, from.ToUnixTimeMilliseconds());
        ContentUris.AppendId(builder, to.ToUnixTimeMilliseconds());
        var uri = builder.Build();
        if (uri is null)
        {
            return [];
        }

        var events = new List<CalendarEvent>();
        using var cursor = resolver.Query(uri, Projection, null, null, "begin ASC");
        while (cursor?.MoveToNext() == true)
        {
            var title = cursor.GetString(0);
            var begin = DateTimeOffset.FromUnixTimeMilliseconds(cursor.GetLong(1));
            var end = DateTimeOffset.FromUnixTimeMilliseconds(cursor.GetLong(2));
            var allDay = cursor.GetInt(3) == 1;
            if (allDay)
            {
                // Android guarda los de todo el día a medianoche UTC: se pasan a la medianoche local.
                begin = LocalMidnight(begin.UtcDateTime);
                end = LocalMidnight(end.UtcDateTime);
            }

            if (end <= begin)
            {
                end = begin.AddMinutes(30);
            }

            events.Add(new CalendarEvent(string.IsNullOrWhiteSpace(title) ? "Sin título" : title.Trim(), begin, end, allDay));
        }

        return events;
    }

    private static DateTimeOffset LocalMidnight(DateTime utc)
    {
        var local = DateTime.SpecifyKind(utc.Date, DateTimeKind.Unspecified);
        return new DateTimeOffset(local, TimeZoneInfo.Local.GetUtcOffset(local));
    }
}
