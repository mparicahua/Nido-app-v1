using Nido.Core.Abstractions;
using Nido.Core.Entities;
using Nido.Infrastructure.Persistence.Records;

namespace Nido.Infrastructure.Persistence.Repositories;

internal sealed class SqliteTaskRepository(NidoDatabase database) : ITaskRepository
{
    public async Task<TaskItem?> GetByIdAsync(Guid id, CancellationToken cancellationToken = default)
    {
        var db = await database.GetConnectionAsync(cancellationToken);
        var rows = await db.QueryAsync<TaskRecord>(
            "SELECT * FROM tasks WHERE id = ? AND deleted_at IS NULL LIMIT 1;", id);
        return rows.Count == 0 ? null : rows[0].ToEntity();
    }

    public async Task<IReadOnlyList<TaskItem>> GetByListAsync(Guid listId, CancellationToken cancellationToken = default)
    {
        var db = await database.GetConnectionAsync(cancellationToken);
        var rows = await db.QueryAsync<TaskRecord>(
            "SELECT * FROM tasks WHERE list_id = ? AND deleted_at IS NULL ORDER BY created_at;", listId);
        return [.. rows.Select(r => r.ToEntity())];
    }

    public async Task<IReadOnlyList<TaskItem>> GetPendingDueBeforeAsync(DateTimeOffset before, CancellationToken cancellationToken = default)
    {
        var db = await database.GetConnectionAsync(cancellationToken);
        var rows = await db.QueryAsync<TaskRecord>(
            """
            SELECT * FROM tasks
            WHERE status = ? AND due_at IS NOT NULL AND due_at < ? AND deleted_at IS NULL
            ORDER BY due_at;
            """,
            (int)TaskItemStatus.Pending,
            before.ToUnixMs());
        return [.. rows.Select(r => r.ToEntity())];
    }

    public async Task<IReadOnlyList<TaskItem>> GetPendingWithoutDueDateAsync(CancellationToken cancellationToken = default)
    {
        var db = await database.GetConnectionAsync(cancellationToken);
        var rows = await db.QueryAsync<TaskRecord>(
            """
            SELECT * FROM tasks
            WHERE status = ? AND due_at IS NULL AND list_id IS NULL AND deleted_at IS NULL
            ORDER BY created_at;
            """,
            (int)TaskItemStatus.Pending);
        return [.. rows.Select(r => r.ToEntity())];
    }

    public async Task<IReadOnlyList<TaskItem>> GetCompletedBetweenAsync(DateTimeOffset from, DateTimeOffset to, CancellationToken cancellationToken = default)
    {
        var db = await database.GetConnectionAsync(cancellationToken);
        var rows = await db.QueryAsync<TaskRecord>(
            """
            SELECT * FROM tasks
            WHERE status = ? AND completed_at >= ? AND completed_at < ? AND deleted_at IS NULL
            ORDER BY completed_at DESC;
            """,
            (int)TaskItemStatus.Done,
            from.ToUnixMs(),
            to.ToUnixMs());
        return [.. rows.Select(r => r.ToEntity())];
    }

    public async Task<IReadOnlyList<TaskItem>> FindPendingByTitleAsync(string normalizedTerm, int limit, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(normalizedTerm);
        var db = await database.GetConnectionAsync(cancellationToken);
        var rows = await db.QueryAsync<TaskRecord>(
            """
            SELECT * FROM tasks
            WHERE status = ? AND normalized_title LIKE ? ESCAPE '\' AND deleted_at IS NULL
            ORDER BY created_at DESC
            LIMIT ?;
            """,
            (int)TaskItemStatus.Pending,
            RecordMapper.ToLikeContains(normalizedTerm),
            limit);
        return [.. rows.Select(r => r.ToEntity())];
    }

    public async Task<IReadOnlyDictionary<Guid, (int Pending, int Total)>> CountByListAsync(CancellationToken cancellationToken = default)
    {
        var db = await database.GetConnectionAsync(cancellationToken);
        var rows = await db.QueryAsync<ListCountRow>(
            """
            SELECT list_id AS ListId,
                   SUM(CASE WHEN status = ? THEN 1 ELSE 0 END) AS Pending,
                   COUNT(*) AS Total
            FROM tasks
            WHERE list_id IS NOT NULL AND deleted_at IS NULL
            GROUP BY list_id;
            """,
            (int)TaskItemStatus.Pending);
        return rows.ToDictionary(r => r.ListId, r => (r.Pending, r.Total));
    }

    public async Task AddAsync(TaskItem task, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(task);
        var db = await database.GetConnectionAsync(cancellationToken);
        await db.InsertAsync(task.ToRecord());
    }

    public async Task UpdateAsync(TaskItem task, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(task);
        var db = await database.GetConnectionAsync(cancellationToken);
        await db.UpdateAsync(task.ToRecord());
    }

    public async Task UpdateWithEventAsync(TaskItem task, CompletionEvent completionEvent, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(task);
        ArgumentNullException.ThrowIfNull(completionEvent);

        var taskRecord = task.ToRecord();
        var eventRecord = completionEvent.ToRecord();
        var db = await database.GetConnectionAsync(cancellationToken);
        await db.RunInTransactionAsync(connection =>
        {
            connection.Update(taskRecord);
            connection.Insert(eventRecord);
        });
    }

    public async Task AddWithEventAsync(TaskItem task, CompletionEvent completionEvent, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(task);
        ArgumentNullException.ThrowIfNull(completionEvent);

        var taskRecord = task.ToRecord();
        var eventRecord = completionEvent.ToRecord();
        var db = await database.GetConnectionAsync(cancellationToken);
        await db.RunInTransactionAsync(connection =>
        {
            connection.Insert(taskRecord);
            connection.Insert(eventRecord);
        });
    }

    /// <summary>Proyección para el conteo agrupado por lista.</summary>
    private sealed class ListCountRow
    {
        public Guid ListId { get; set; }

        public int Pending { get; set; }

        public int Total { get; set; }
    }
}
