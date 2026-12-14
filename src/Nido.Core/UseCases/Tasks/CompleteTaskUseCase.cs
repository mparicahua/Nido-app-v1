using Nido.Core.Abstractions;
using Nido.Core.Common;
using Nido.Core.Entities;

namespace Nido.Core.UseCases.Tasks;

/// <summary>
/// Marca una tarea como hecha y deja constancia en el historial. Si se repite, crea la siguiente
/// con la próxima fecha que toca.
/// </summary>
public sealed class CompleteTaskUseCase(ITaskRepository tasks, TimeProvider timeProvider)
{
    public async Task<CompletionEvent> ExecuteAsync(Guid taskId, EntitySource source = EntitySource.Manual, CancellationToken cancellationToken = default)
    {
        var task = await tasks.GetByIdAsync(taskId, cancellationToken) ?? throw NotFoundException.For<TaskItem>(taskId);

        var now = timeProvider.GetUtcNow();
        var completionEvent = task.Complete(IdGenerator.NewId(timeProvider), now, source);
        await tasks.UpdateWithEventAsync(task, completionEvent, cancellationToken);

        if (task.NextOccurrence(IdGenerator.NewId(timeProvider), now, timeProvider.LocalTimeZone) is { } next)
        {
            await tasks.AddAsync(next, cancellationToken);
        }

        return completionEvent;
    }
}
