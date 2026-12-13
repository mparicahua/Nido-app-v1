using Nido.Core.Abstractions;
using Nido.Core.Entities;
using Nido.Infrastructure.Persistence.Records;

namespace Nido.Infrastructure.Persistence.Repositories;

internal sealed class SqliteTaskListRepository(NidoDatabase database) : ITaskListRepository
{
    public async Task<TaskList?> GetByIdAsync(Guid id, CancellationToken cancellationToken = default)
    {
        var db = await database.GetConnectionAsync(cancellationToken);
        var rows = await db.QueryAsync<TaskListRecord>(
            "SELECT * FROM task_lists WHERE id = ? AND deleted_at IS NULL LIMIT 1;", id);
        return rows.Count == 0 ? null : rows[0].ToEntity();
    }

    public async Task<IReadOnlyList<TaskList>> GetAllAsync(CancellationToken cancellationToken = default)
    {
        var db = await database.GetConnectionAsync(cancellationToken);
        var rows = await db.QueryAsync<TaskListRecord>(
            "SELECT * FROM task_lists WHERE deleted_at IS NULL ORDER BY sort_order, created_at;");
        return [.. rows.Select(r => r.ToEntity())];
    }

    public async Task AddAsync(TaskList list, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(list);
        var db = await database.GetConnectionAsync(cancellationToken);
        await db.InsertAsync(list.ToRecord());
    }

    public async Task UpdateAsync(TaskList list, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(list);
        var db = await database.GetConnectionAsync(cancellationToken);
        await db.UpdateAsync(list.ToRecord());
    }
}
