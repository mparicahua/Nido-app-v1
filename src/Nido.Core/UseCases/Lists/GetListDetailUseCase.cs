using Nido.Core.Abstractions;
using Nido.Core.Common;
using Nido.Core.Entities;

namespace Nido.Core.UseCases.Lists;

/// <param name="Tasks">Primero las pendientes (más antiguas arriba), luego las hechas (más recientes arriba).</param>
public sealed record ListDetail(TaskList List, IReadOnlyList<TaskItem> Tasks)
{
    public int PendingCount => Tasks.Count(t => !t.IsDone);
}

/// <summary>Una lista con sus elementos, ordenados para mostrarse.</summary>
public sealed class GetListDetailUseCase(ITaskListRepository lists, ITaskRepository tasks)
{
    public async Task<ListDetail> ExecuteAsync(Guid listId, CancellationToken cancellationToken = default)
    {
        var list = await lists.GetByIdAsync(listId, cancellationToken) ?? throw NotFoundException.For<TaskList>(listId);
        var items = await tasks.GetByListAsync(listId, cancellationToken);

        var pending = items.Where(t => !t.IsDone).OrderBy(t => t.CreatedAt);
        var done = items.Where(t => t.IsDone).OrderByDescending(t => t.CompletedAt);
        return new ListDetail(list, [.. pending, .. done]);
    }
}
