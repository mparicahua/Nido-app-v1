using Nido.Core.Abstractions;
using Nido.Core.Common;
using Nido.Core.Entities;

namespace Nido.Core.UseCases.Tasks;

/// <summary>Borrado lógico: la fila se conserva con <c>deleted_at</c> para poder sincronizar la eliminación.</summary>
public sealed class DeleteTaskUseCase(ITaskRepository tasks, TimeProvider timeProvider)
{
    public async Task ExecuteAsync(Guid taskId, CancellationToken cancellationToken = default)
    {
        var task = await tasks.GetByIdAsync(taskId, cancellationToken) ?? throw NotFoundException.For<TaskItem>(taskId);

        task.SoftDelete(timeProvider.GetUtcNow());
        await tasks.UpdateAsync(task, cancellationToken);
    }
}
