using Nido.Core.Abstractions;
using Nido.Core.Entities;
using Nido.Infrastructure.Persistence.Records;

namespace Nido.Infrastructure.Persistence.Repositories;

internal sealed class SqliteCompletionHistoryRepository(NidoDatabase database) : ICompletionHistoryRepository
{
    public async Task<IReadOnlyList<CompletionEvent>> FindByTitleAsync(string normalizedTerm, int limit, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(normalizedTerm);
        var db = await database.GetConnectionAsync(cancellationToken);
        var rows = await db.QueryAsync<CompletionEventRecord>(
            """
            SELECT * FROM completion_events
            WHERE normalized_title LIKE ? ESCAPE '\' AND deleted_at IS NULL
            ORDER BY occurred_at DESC
            LIMIT ?;
            """,
            RecordMapper.ToLikeContains(normalizedTerm),
            limit);
        return [.. rows.Select(r => r.ToEntity())];
    }

    public async Task<IReadOnlyList<CompletionEvent>> GetForTaskAsync(Guid taskId, CancellationToken cancellationToken = default)
    {
        var db = await database.GetConnectionAsync(cancellationToken);
        var rows = await db.QueryAsync<CompletionEventRecord>(
            "SELECT * FROM completion_events WHERE task_id = ? AND deleted_at IS NULL ORDER BY occurred_at DESC;", taskId);
        return [.. rows.Select(r => r.ToEntity())];
    }

    public async Task<IReadOnlyList<CompletionEvent>> GetRecentAsync(int limit, CancellationToken cancellationToken = default)
    {
        var db = await database.GetConnectionAsync(cancellationToken);
        var rows = await db.QueryAsync<CompletionEventRecord>(
            "SELECT * FROM completion_events WHERE deleted_at IS NULL ORDER BY occurred_at DESC LIMIT ?;", limit);
        return [.. rows.Select(r => r.ToEntity())];
    }
}
