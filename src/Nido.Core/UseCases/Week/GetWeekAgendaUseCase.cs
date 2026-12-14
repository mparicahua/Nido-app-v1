using Nido.Core.Abstractions;
using Nido.Core.Common;
using Nido.Core.Entities;

namespace Nido.Core.UseCases.Week;

/// <summary>Algo que ocupa un momento del día: una tarea de Nido o un evento del calendario.</summary>
/// <param name="Title">Título.</param>
/// <param name="Start">Inicio.</param>
/// <param name="End">Fin (en las tareas, su inicio más <see cref="ScheduleRules.TaskDuration"/>).</param>
/// <param name="IsCalendar">Viene del calendario del teléfono (solo lectura).</param>
/// <param name="AllDay">Evento de todo el día.</param>
/// <param name="TaskId">La tarea, si es de Nido.</param>
/// <param name="ListId">Lista de la tarea.</param>
/// <param name="Repeat">Si la tarea se repite.</param>
/// <param name="ClashesWith">Título del evento con el que choca la tarea, si choca.</param>
public sealed record AgendaItem(
    string Title,
    DateTimeOffset Start,
    DateTimeOffset End,
    bool IsCalendar,
    bool AllDay = false,
    Guid? TaskId = null,
    Guid? ListId = null,
    TaskRepeat Repeat = TaskRepeat.None,
    string? ClashesWith = null);

/// <summary>Un día de la semana con lo que tiene, en orden.</summary>
public sealed record AgendaDay(DateOnly Date, bool IsToday, IReadOnlyList<AgendaItem> Items)
{
    public int TaskCount => Items.Count(i => !i.IsCalendar);

    public int EventCount => Items.Count(i => i.IsCalendar);

    public bool HasClash => Items.Any(i => i.ClashesWith is not null);
}

/// <summary>Una tarea que cae en medio de un evento, con la hora libre que Nido propone.</summary>
public sealed record ScheduleClash(
    Guid TaskId,
    string TaskTitle,
    string EventTitle,
    DateTimeOffset TaskStart,
    DateTimeOffset? SuggestedStart);

/// <summary>La semana de lunes a domingo.</summary>
public sealed record WeekAgenda(DateOnly WeekStart, IReadOnlyList<AgendaDay> Days, IReadOnlyList<ScheduleClash> Clashes);

/// <summary>
/// La semana de un día: tareas pendientes con hora y eventos del calendario, los choques entre ellos
/// y una hora libre para cada choque que todavía no pasó.
/// </summary>
public sealed class GetWeekAgendaUseCase(ITaskRepository tasks, ICalendarReader calendar, TimeProvider timeProvider)
{
    public const int Days = 7;

    /// <summary>El lunes de la semana de <paramref name="day"/>.</summary>
    public static DateOnly WeekStartOf(DateOnly day) => day.AddDays(-(((int)day.DayOfWeek + 6) % 7));

    public async Task<WeekAgenda> ExecuteAsync(DateOnly day, bool includeCalendar = true, CancellationToken cancellationToken = default)
    {
        var zone = timeProvider.LocalTimeZone;
        var now = timeProvider.GetUtcNow();
        var today = DateOnly.FromDateTime(TimeZoneInfo.ConvertTime(now, zone).Date);
        var weekStart = WeekStartOf(day);
        var from = Midnight(weekStart, zone);
        var to = Midnight(weekStart.AddDays(Days), zone);

        var pending = (await tasks.GetPendingDueBeforeAsync(to, cancellationToken))
            .Where(t => t.DueAt is { } due && due >= from)
            .ToList();
        IReadOnlyList<CalendarEvent> events = includeCalendar
            ? await calendar.GetEventsAsync(from, to, cancellationToken)
            : [];

        var days = new List<AgendaDay>(Days);
        var clashes = new List<ScheduleClash>();
        for (var i = 0; i < Days; i++)
        {
            var date = weekStart.AddDays(i);
            var dayStart = Midnight(date, zone);
            var dayEnd = Midnight(date.AddDays(1), zone);

            var dayEvents = events.Where(e => e.End > dayStart && e.Start < dayEnd).ToList();
            var timed = dayEvents.Where(e => !e.AllDay).ToList();
            var dayTasks = pending
                .Where(t => t.DueAt >= dayStart && t.DueAt < dayEnd)
                .OrderBy(t => t.DueAt)
                .ToList();

            var items = dayEvents
                .Select(e => new AgendaItem(e.Title, e.Start, e.End, IsCalendar: true, e.AllDay))
                .ToList();

            foreach (var task in dayTasks)
            {
                var start = task.DueAt!.Value;
                var clash = timed.FirstOrDefault(e => ScheduleRules.Clashes(start, e.Start, e.End));
                items.Add(new AgendaItem(
                    task.Title,
                    start,
                    start + ScheduleRules.TaskDuration,
                    IsCalendar: false,
                    TaskId: task.Id,
                    ListId: task.ListId,
                    Repeat: task.Repeat,
                    ClashesWith: clash?.Title));

                if (clash is not null && start >= now)
                {
                    var busy = timed
                        .Select(e => (e.Start, e.End))
                        .Concat(dayTasks.Where(t => t.Id != task.Id).Select(t => (t.DueAt!.Value, t.DueAt!.Value + ScheduleRules.TaskDuration)));
                    clashes.Add(new ScheduleClash(
                        task.Id,
                        task.Title,
                        clash.Title,
                        start,
                        ScheduleRules.SuggestSlot(date, clash.Start, clash.End, busy, now, zone)));
                }
            }

            days.Add(new AgendaDay(
                date,
                date == today,
                [.. items.OrderBy(it => it.AllDay ? 0 : 1).ThenBy(it => it.Start).ThenBy(it => it.IsCalendar ? 0 : 1)]));
        }

        return new WeekAgenda(weekStart, days, clashes);
    }

    private static DateTimeOffset Midnight(DateOnly date, TimeZoneInfo zone)
    {
        var local = date.ToDateTime(TimeOnly.MinValue, DateTimeKind.Unspecified);
        return new DateTimeOffset(local, zone.GetUtcOffset(local));
    }
}
