using Nido.Core.Abstractions;
using Nido.Core.Entities;

namespace Nido.Core.UseCases.Lists;

public sealed record ListSummary(TaskList List, int PendingCount, int TotalCount)
{
    public int DoneCount => TotalCount - PendingCount;
}

public sealed class GetListsOverviewUseCase(ITaskListRepository lists, ITaskRepository tasks)
{
    public async Task<IReadOnlyList<ListSummary>> ExecuteAsync(CancellationToken cancellationToken = default)
    {
        var allLists = await lists.GetAllAsync(cancellationToken);
        var counts = await tasks.CountByListAsync(cancellationToken);

        return allLists
            .Select(list => counts.TryGetValue(list.Id, out var c)
                ? new ListSummary(list, c.Pending, c.Total)
                : new ListSummary(list, 0, 0))
            .ToList();
    }
}
