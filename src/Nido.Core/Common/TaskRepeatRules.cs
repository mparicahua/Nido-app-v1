using System.Globalization;
using Nido.Core.Entities;

namespace Nido.Core.Common;

/// <summary>Fechas de las tareas que se repiten y su texto para la pantalla.</summary>
public static class TaskRepeatRules
{
    /// <summary>Hora de una tarea que se repite sin hora.</summary>
    public static readonly TimeOnly DefaultTime = new(9, 0);

    private static readonly CultureInfo Spanish = CultureInfo.GetCultureInfo("es");

    /// <summary>
    /// La siguiente vez que toca, después de <paramref name="now"/>, contando desde la fecha de la
    /// tarea (o desde hoy a las 9:00 si no tenía). Conserva la hora y, en las mensuales, el día del mes.
    /// </summary>
    public static DateTimeOffset NextDue(DateTimeOffset? dueAt, TaskRepeat repeat, DateTimeOffset now, TimeZoneInfo zone)
    {
        ArgumentNullException.ThrowIfNull(zone);
        if (repeat == TaskRepeat.None)
        {
            throw new ArgumentOutOfRangeException(nameof(repeat), "La tarea no se repite.");
        }

        var localNow = TimeZoneInfo.ConvertTime(now, zone).DateTime;
        var start = dueAt is { } due
            ? TimeZoneInfo.ConvertTime(due, zone).DateTime
            : localNow.Date + DefaultTime.ToTimeSpan();

        var dayOfMonth = start.Day;
        var next = start;
        var months = 0;
        do
        {
            switch (repeat)
            {
                case TaskRepeat.Daily:
                    next = next.AddDays(1);
                    break;
                case TaskRepeat.Weekdays:
                    do
                    {
                        next = next.AddDays(1);
                    }
                    while (next.DayOfWeek is DayOfWeek.Saturday or DayOfWeek.Sunday);
                    break;
                case TaskRepeat.Weekly:
                    next = next.AddDays(7);
                    break;
                default:
                    // Siempre desde el día original: el 31 cae el 30 en abril y vuelve al 31 en mayo.
                    months++;
                    var month = start.AddMonths(months);
                    var day = Math.Min(dayOfMonth, DateTime.DaysInMonth(month.Year, month.Month));
                    next = new DateTime(month.Year, month.Month, day, start.Hour, start.Minute, 0, DateTimeKind.Unspecified);
                    break;
            }
        }
        while (next <= localNow);

        var unspecified = DateTime.SpecifyKind(next, DateTimeKind.Unspecified);
        return new DateTimeOffset(unspecified, zone.GetUtcOffset(unspecified));
    }

    /// <summary>"todos los días", "de lunes a viernes", "cada lunes", "cada mes, el 15" (en minúscula, para frases).</summary>
    public static string Describe(TaskRepeat repeat, DateTimeOffset? dueAt, TimeZoneInfo zone)
    {
        ArgumentNullException.ThrowIfNull(zone);
        var local = dueAt is { } due ? TimeZoneInfo.ConvertTime(due, zone) : (DateTimeOffset?)null;
        return repeat switch
        {
            TaskRepeat.Daily => "todos los días",
            TaskRepeat.Weekdays => "de lunes a viernes",
            TaskRepeat.Weekly => local is { } w ? $"cada {w.ToString("dddd", Spanish)}" : "cada semana",
            TaskRepeat.Monthly => local is { } m ? $"cada mes, el {m.Day}" : "cada mes",
            _ => string.Empty,
        };
    }
}
