using Nido.Core.Abstractions;

namespace Nido.Core.UseCases.Tasks;

/// <summary>Un día de la tira semanal de "Hoy".</summary>
/// <param name="Date">Fecha local.</param>
/// <param name="PendingCount">Tareas pendientes con fecha ese día.</param>
/// <param name="IsToday">Si es el día de hoy.</param>
public sealed record WeekDay(DateOnly Date, int PendingCount, bool IsToday);

/// <summary>Los próximos siete días, empezando hoy, con cuántas tareas pendientes vencen cada uno.</summary>
public sealed class GetWeekUseCase(ITaskRepository tasks, TimeProvider timeProvider)
{
    public const int Days = 7;

    public async Task<IReadOnlyList<WeekDay>> ExecuteAsync(CancellationToken cancellationToken = default)
    {
        var zone = timeProvider.LocalTimeZone;
        var today = DateOnly.FromDateTime(TimeZoneInfo.ConvertTime(timeProvider.GetUtcNow(), zone).Date);
        var lastMidnight = today.AddDays(Days).ToDateTime(TimeOnly.MinValue);
        var end = new DateTimeOffset(lastMidnight, zone.GetUtcOffset(lastMidnight));

        var pending = await tasks.GetPendingDueBeforeAsync(end, cancellationToken);
        var counts = pending
            .Where(t => t.DueAt is not null)
            .GroupBy(t => DateOnly.FromDateTime(TimeZoneInfo.ConvertTime(t.DueAt!.Value, zone).Date))
            .ToDictionary(g => g.Key, g => g.Count());

        return Enumerable.Range(0, Days)
            .Select(i => today.AddDays(i))
            .Select(d => new WeekDay(d, counts.GetValueOrDefault(d), d == today))
            .ToList();
    }
}
