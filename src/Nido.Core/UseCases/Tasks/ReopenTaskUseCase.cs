using Nido.Core.Abstractions;
using Nido.Core.Common;
using Nido.Core.Entities;

namespace Nido.Core.UseCases.Tasks;

/// <summary>Devuelve una tarea a pendiente (se registra también en el historial).</summary>
public sealed class ReopenTaskUseCase(ITaskRepository tasks, TimeProvider timeProvider)
{
    public async Task<CompletionEvent> ExecuteAsync(Guid taskId, EntitySource source = EntitySource.Manual, CancellationToken cancellationToken = default)
    {
        var task = await tasks.GetByIdAsync(taskId, cancellationToken) ?? throw NotFoundException.For<TaskItem>(taskId);

        var reopenEvent = task.Reopen(IdGenerator.NewId(timeProvider), timeProvider.GetUtcNow(), source);
        await tasks.UpdateWithEventAsync(task, reopenEvent, cancellationToken);
        return reopenEvent;
    }
}
