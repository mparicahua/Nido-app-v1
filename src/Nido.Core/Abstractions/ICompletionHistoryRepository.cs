using Nido.Core.Entities;

namespace Nido.Core.Abstractions;

/// <summary>
/// Historial append-only de tareas hechas y reabiertas.
/// Los eventos se escriben junto con la tarea vía <see cref="ITaskRepository.UpdateWithEventAsync"/>.
/// </summary>
public interface ICompletionHistoryRepository
{
    /// <summary>
    /// Eventos cuyo título normalizado contiene <paramref name="normalizedTerm"/>,
    /// del más reciente al más antiguo.
    /// </summary>
    Task<IReadOnlyList<CompletionEvent>> FindByTitleAsync(string normalizedTerm, int limit, CancellationToken cancellationToken = default);

    Task<IReadOnlyList<CompletionEvent>> GetForTaskAsync(Guid taskId, CancellationToken cancellationToken = default);

    Task<IReadOnlyList<CompletionEvent>> GetRecentAsync(int limit, CancellationToken cancellationToken = default);
}
