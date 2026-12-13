using Nido.Core.Entities;

namespace Nido.Core.Abstractions;

public interface ITaskListRepository
{
    Task<TaskList?> GetByIdAsync(Guid id, CancellationToken cancellationToken = default);

    /// <summary>Listas activas ordenadas por <see cref="TaskList.SortOrder"/>.</summary>
    Task<IReadOnlyList<TaskList>> GetAllAsync(CancellationToken cancellationToken = default);

    Task AddAsync(TaskList list, CancellationToken cancellationToken = default);

    Task UpdateAsync(TaskList list, CancellationToken cancellationToken = default);
}
