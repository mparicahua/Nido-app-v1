using Nido.Core.Abstractions;
using Nido.Core.Common;
using Nido.Core.Entities;

namespace Nido.Core.UseCases.Tasks;

/// <summary>Cambia la hora de una tarea (p. ej. para que no choque con una reunión).</summary>
public sealed class RescheduleTaskUseCase(ITaskRepository tasks, TimeProvider timeProvider)
{
    public async Task<TaskItem> ExecuteAsync(Guid taskId, DateTimeOffset? dueAt, CancellationToken cancellationToken = default)
    {
        var task = await tasks.GetByIdAsync(taskId, cancellationToken) ?? throw NotFoundException.For<TaskItem>(taskId);
        task.Reschedule(dueAt, timeProvider.GetUtcNow());
        await tasks.UpdateAsync(task, cancellationToken);
        return task;
    }
}
