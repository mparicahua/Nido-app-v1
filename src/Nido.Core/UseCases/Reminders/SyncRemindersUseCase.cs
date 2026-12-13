using Nido.Core.Abstractions;

namespace Nido.Core.UseCases.Reminders;

/// <summary>
/// Programa un aviso por cada tarea pendiente con fecha y hora en el futuro (las más próximas
/// primero) y cancela los que sobran: tareas hechas, borradas o cambiadas de hora.
/// </summary>
public sealed class SyncRemindersUseCase(
    ITaskRepository tasks,
    ITaskListRepository lists,
    IReminderScheduler scheduler,
    TimeProvider timeProvider)
{
    /// <summary>Android limita las alarmas por app; con esto sobra para las próximas semanas.</summary>
    public const int MaxReminders = 50;

    /// <summary>Hasta cuándo se programan avisos; lo que está más lejos se programa en otra sincronización.</summary>
    public static readonly TimeSpan Horizon = TimeSpan.FromDays(60);

    /// <param name="enabled">Si el usuario apagó los avisos en Perfil, se cancelan todos.</param>
    /// <returns>Los avisos que quedaron programados.</returns>
    public async Task<IReadOnlyList<Reminder>> ExecuteAsync(bool enabled = true, CancellationToken cancellationToken = default)
    {
        if (!enabled)
        {
            await scheduler.ReplaceAllAsync([], cancellationToken);
            return [];
        }

        var now = timeProvider.GetUtcNow();
        var due = await tasks.GetPendingDueBeforeAsync(now + Horizon, cancellationToken);
        var listNames = (await lists.GetAllAsync(cancellationToken)).ToDictionary(l => l.Id, l => l.Name);

        var reminders = due
            .Where(t => t.DueAt > now)
            .OrderBy(t => t.DueAt)
            .Take(MaxReminders)
            .Select(t => new Reminder(
                t.Id,
                t.Title,
                t.DueAt!.Value,
                t.ListId is { } listId && listNames.TryGetValue(listId, out var name) ? name : null))
            .ToList();

        await scheduler.ReplaceAllAsync(reminders, cancellationToken);
        return reminders;
    }
}
