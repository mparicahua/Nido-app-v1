using Nido.Core.Abstractions;
using Nido.Core.Common;
using Nido.Core.Entities;

namespace Nido.Core.UseCases.Tasks;

/// <summary>Marca una tarea como hecha y deja constancia en el historial.</summary>
public sealed class CompleteTaskUseCase(ITaskRepository tasks, TimeProvider timeProvider)
{
    public async Task<CompletionEvent> ExecuteAsync(Guid taskId, EntitySource source = EntitySource.Manual, CancellationToken cancellationToken = default)
    {
        var task = await tasks.GetByIdAsync(taskId, cancellationToken) ?? throw NotFoundException.For<TaskItem>(taskId);

        var completionEvent = task.Complete(IdGenerator.NewId(timeProvider), timeProvider.GetUtcNow(), source);
        await tasks.UpdateWithEventAsync(task, completionEvent, cancellationToken);
        return completionEvent;
    }
}
