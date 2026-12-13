using Nido.Core.Abstractions;
using Nido.Core.Common;
using Nido.Core.Entities;

namespace Nido.Core.UseCases.Memories;

public sealed class SearchMemoriesUseCase(IMemoryNoteRepository memories)
{
    private const int DefaultLimit = 20;

    /// <summary>Busca recuerdos por texto; con una consulta vacía devuelve los más recientes.</summary>
    public Task<IReadOnlyList<MemoryNote>> ExecuteAsync(string? query, CancellationToken cancellationToken = default)
    {
        var term = TextNormalizer.Normalize(query);
        return term.Length == 0
            ? memories.GetRecentAsync(DefaultLimit, cancellationToken)
            : memories.SearchAsync(term, DefaultLimit, cancellationToken);
    }
}
