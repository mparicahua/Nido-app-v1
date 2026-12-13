using Nido.Core.Abstractions;
using Nido.Core.Entities;

namespace Nido.Core.UseCases.Tasks;

/// <summary>Resumen de la pantalla "Hoy".</summary>
/// <param name="Overdue">Pendientes cuya fecha ya pasó antes de hoy.</param>
/// <param name="DueToday">Pendientes que vencen hoy.</param>
/// <param name="Anytime">Pendientes sin fecha.</param>
/// <param name="CompletedToday">Hechas hoy.</param>
public sealed record TodayOverview(
    IReadOnlyList<TaskItem> Overdue,
    IReadOnlyList<TaskItem> DueToday,
    IReadOnlyList<TaskItem> Anytime,
    IReadOnlyList<TaskItem> CompletedToday)
{
    public int PendingCount => Overdue.Count + DueToday.Count;

    public int TotalForToday => PendingCount + CompletedToday.Count;

    /// <summary>Progreso del día entre 0 y 1.</summary>
    public double Progress => TotalForToday == 0 ? 0 : (double)CompletedToday.Count / TotalForToday;
}

public sealed class GetTodayUseCase(ITaskRepository tasks, TimeProvider timeProvider)
{
    public async Task<TodayOverview> ExecuteAsync(CancellationToken cancellationToken = default)
    {
        var (startOfDay, endOfDay) = GetLocalDayBounds();

        var pending = await tasks.GetPendingDueBeforeAsync(endOfDay, cancellationToken);
        var anytime = await tasks.GetPendingWithoutDueDateAsync(cancellationToken);
        var completed = await tasks.GetCompletedBetweenAsync(startOfDay, endOfDay, cancellationToken);

        var overdue = pending.Where(t => t.DueAt < startOfDay).OrderBy(t => t.DueAt).ToList();
        var dueToday = pending.Where(t => t.DueAt >= startOfDay).OrderBy(t => t.DueAt).ToList();

        return new TodayOverview(
            overdue,
            dueToday,
            anytime.OrderBy(t => t.CreatedAt).ToList(),
            completed.OrderByDescending(t => t.CompletedAt).ToList());
    }

    private (DateTimeOffset Start, DateTimeOffset End) GetLocalDayBounds()
    {
        var zone = timeProvider.LocalTimeZone;
        var localNow = TimeZoneInfo.ConvertTime(timeProvider.GetUtcNow(), zone);
        var localMidnight = localNow.Date;

        var start = new DateTimeOffset(localMidnight, zone.GetUtcOffset(localMidnight));
        var nextMidnight = localMidnight.AddDays(1);
        var end = new DateTimeOffset(nextMidnight, zone.GetUtcOffset(nextMidnight));
        return (start, end);
    }
}
