using Nido.Core.Abstractions;
using Nido.Core.Entities;
using Nido.Infrastructure.Persistence.Records;

namespace Nido.Infrastructure.Persistence.Repositories;

internal sealed class SqliteMemoryNoteRepository(NidoDatabase database) : IMemoryNoteRepository
{
    public async Task AddAsync(MemoryNote note, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(note);
        var db = await database.GetConnectionAsync(cancellationToken);
        await db.InsertAsync(note.ToRecord());
    }

    public async Task UpdateAsync(MemoryNote note, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(note);
        var db = await database.GetConnectionAsync(cancellationToken);
        await db.UpdateAsync(note.ToRecord());
    }

    public async Task<IReadOnlyList<MemoryNote>> GetRecentAsync(int limit, CancellationToken cancellationToken = default)
    {
        var db = await database.GetConnectionAsync(cancellationToken);
        var rows = await db.QueryAsync<MemoryNoteRecord>(
            "SELECT * FROM memory_notes WHERE deleted_at IS NULL ORDER BY created_at DESC LIMIT ?;", limit);
        return [.. rows.Select(r => r.ToEntity())];
    }

    public async Task<IReadOnlyList<MemoryNote>> SearchAsync(string normalizedTerm, int limit, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(normalizedTerm);
        var db = await database.GetConnectionAsync(cancellationToken);
        var rows = await db.QueryAsync<MemoryNoteRecord>(
            """
            SELECT * FROM memory_notes
            WHERE normalized_content LIKE ? ESCAPE '\' AND deleted_at IS NULL
            ORDER BY created_at DESC
            LIMIT ?;
            """,
            RecordMapper.ToLikeContains(normalizedTerm),
            limit);
        return [.. rows.Select(r => r.ToEntity())];
    }
}
