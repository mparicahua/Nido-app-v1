namespace Nido.Core.Common;

/// <summary>
/// Choques de horario y huecos libres en un día. Una tarea con hora ocupa
/// <see cref="TaskDuration"/>; un evento del calendario, de su inicio a su fin.
/// </summary>
public static class ScheduleRules
{
    /// <summary>Lo que se supone que dura una tarea con hora (no guardamos duración).</summary>
    public static readonly TimeSpan TaskDuration = TimeSpan.FromMinutes(30);

    /// <summary>Desde qué hora se proponen huecos.</summary>
    public static readonly TimeOnly DayStart = new(7, 0);

    /// <summary>Hasta qué hora se proponen huecos.</summary>
    public static readonly TimeOnly DayEnd = new(22, 0);

    /// <summary>Si la hora de la tarea cae dentro de un evento.</summary>
    public static bool Clashes(DateTimeOffset taskStart, DateTimeOffset eventStart, DateTimeOffset eventEnd) =>
        taskStart >= eventStart && taskStart < eventEnd;

    /// <summary>
    /// Hora propuesta para mover una tarea que choca con <paramref name="clashStart"/>–<paramref name="clashEnd"/>:
    /// el hueco libre justo antes del evento (como mucho una hora antes) o, si no hay, el primero
    /// después. Nunca en el pasado ni fuera de 7:00–22:00. <c>null</c> si el día está lleno.
    /// </summary>
    /// <param name="day">Día local de la tarea.</param>
    /// <param name="busy">Lo que ocupa ese día, sin la propia tarea.</param>
    public static DateTimeOffset? SuggestSlot(
        DateOnly day,
        DateTimeOffset clashStart,
        DateTimeOffset clashEnd,
        IEnumerable<(DateTimeOffset Start, DateTimeOffset End)> busy,
        DateTimeOffset now,
        TimeZoneInfo zone)
    {
        ArgumentNullException.ThrowIfNull(zone);
        var windowStart = Local(day, DayStart, zone);
        var windowEnd = Local(day, DayEnd, zone);
        if (now > windowStart)
        {
            windowStart = RoundUp(now, TimeSpan.FromMinutes(15));
        }

        var gaps = FreeGaps(windowStart, windowEnd, busy.Append((clashStart, clashEnd)))
            .Where(g => g.End - g.Start >= TaskDuration)
            .ToList();

        var before = gaps.FindLastIndex(g => g.End <= clashStart);
        if (before >= 0)
        {
            var gap = gaps[before];
            var start = gap.End - TimeSpan.FromHours(1);
            return start > gap.Start ? start : gap.Start;
        }

        var after = gaps.FindIndex(g => g.Start >= clashEnd);
        return after >= 0 ? gaps[after].Start : null;
    }

    /// <summary>Los intervalos libres de [from, to) que deja lo ocupado.</summary>
    public static IReadOnlyList<(DateTimeOffset Start, DateTimeOffset End)> FreeGaps(
        DateTimeOffset from,
        DateTimeOffset to,
        IEnumerable<(DateTimeOffset Start, DateTimeOffset End)> busy)
    {
        var gaps = new List<(DateTimeOffset, DateTimeOffset)>();
        var cursor = from;
        foreach (var (start, end) in busy.Where(b => b.End > from && b.Start < to).OrderBy(b => b.Start))
        {
            if (start > cursor)
            {
                gaps.Add((cursor, start));
            }

            if (end > cursor)
            {
                cursor = end;
            }
        }

        if (cursor < to)
        {
            gaps.Add((cursor, to));
        }

        return gaps;
    }

    private static DateTimeOffset Local(DateOnly day, TimeOnly time, TimeZoneInfo zone)
    {
        var local = day.ToDateTime(time, DateTimeKind.Unspecified);
        return new DateTimeOffset(local, zone.GetUtcOffset(local));
    }

    private static DateTimeOffset RoundUp(DateTimeOffset value, TimeSpan step)
    {
        var ticks = (value.Ticks + step.Ticks - 1) / step.Ticks * step.Ticks;
        return new DateTimeOffset(ticks, value.Offset);
    }
}
