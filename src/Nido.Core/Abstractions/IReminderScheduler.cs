namespace Nido.Core.Abstractions;

/// <summary>Un aviso del teléfono a la hora de una tarea.</summary>
/// <param name="ListName">Lista de la tarea, para el texto del aviso.</param>
public sealed record Reminder(Guid TaskId, string Title, DateTimeOffset At, string? ListName = null);

/// <summary>
/// Programa los avisos del teléfono. La implementación de Android usa <c>AlarmManager</c> y una
/// notificación; vuelve a programarlos al reiniciar el teléfono.
/// </summary>
public interface IReminderScheduler
{
    /// <summary>Deja programados exactamente estos avisos: cancela los anteriores que ya no estén.</summary>
    Task ReplaceAllAsync(IReadOnlyList<Reminder> reminders, CancellationToken cancellationToken = default);
}
