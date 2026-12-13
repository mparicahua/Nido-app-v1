using Nido.Core.Entities;

namespace Nido.Core.Abstractions;

public interface IMemoryNoteRepository
{
    Task AddAsync(MemoryNote note, CancellationToken cancellationToken = default);

    Task UpdateAsync(MemoryNote note, CancellationToken cancellationToken = default);

    Task<IReadOnlyList<MemoryNote>> GetRecentAsync(int limit, CancellationToken cancellationToken = default);

    /// <summary>Recuerdos cuyo contenido normalizado contiene el término, del más reciente al más antiguo.</summary>
    Task<IReadOnlyList<MemoryNote>> SearchAsync(string normalizedTerm, int limit, CancellationToken cancellationToken = default);
}
