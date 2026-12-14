using Nido.Core.Abstractions;

namespace Nido.App.Reminders;

/// <summary>Avisos con <c>AlarmManager</c> y una notificación (ver <see cref="ReminderAlarms"/>).</summary>
public sealed class AndroidReminderScheduler : IReminderScheduler
{
    public Task ReplaceAllAsync(IReadOnlyList<Reminder> reminders, CancellationToken cancellationToken = default)
    {
        ReminderAlarms.ReplaceAll(Platform.AppContext, reminders);
        return Task.CompletedTask;
    }
}
