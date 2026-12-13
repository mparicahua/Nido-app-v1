using Nido.Core.Entities;

namespace Nido.Core.Abstractions;

/// <summary>
/// Persistencia de tareas. Las implementaciones deben excluir siempre las filas con borrado lógico
/// salvo que el método indique lo contrario.
/// </summary>
public interface ITaskRepository
{
    Task<TaskItem?> GetByIdAsync(Guid id, CancellationToken cancellationToken = default);

    Task<IReadOnlyList<TaskItem>> GetByListAsync(Guid listId, CancellationToken cancellationToken = default);

    /// <summary>Tareas pendientes con fecha límite anterior a <paramref name="before"/> (incluye atrasadas).</summary>
    Task<IReadOnlyList<TaskItem>> GetPendingDueBeforeAsync(DateTimeOffset before, CancellationToken cancellationToken = default);

    /// <summary>Tareas pendientes sin fecha límite.</summary>
    Task<IReadOnlyList<TaskItem>> GetPendingWithoutDueDateAsync(CancellationToken cancellationToken = default);

    /// <summary>Tareas marcadas como hechas dentro del intervalo [from, to).</summary>
    Task<IReadOnlyList<TaskItem>> GetCompletedBetweenAsync(DateTimeOffset from, DateTimeOffset to, CancellationToken cancellationToken = default);

    /// <summary>
    /// Tareas pendientes cuyo título normalizado contiene <paramref name="normalizedTerm"/>,
    /// de la más reciente a la más antigua. Para "ya compré aceite" → la tarea "Aceite de oliva".
    /// </summary>
    Task<IReadOnlyList<TaskItem>> FindPendingByTitleAsync(string normalizedTerm, int limit, CancellationToken cancellationToken = default);

    /// <summary>Número de tareas por lista: (pendientes, total).</summary>
    Task<IReadOnlyDictionary<Guid, (int Pending, int Total)>> CountByListAsync(CancellationToken cancellationToken = default);

    Task AddAsync(TaskItem task, CancellationToken cancellationToken = default);

    Task UpdateAsync(TaskItem task, CancellationToken cancellationToken = default);

    /// <summary>
    /// Inserta una tarea nueva junto con su evento de historial en una sola transacción
    /// (p. ej. algo que se registra directamente como hecho).
    /// </summary>
    Task AddWithEventAsync(TaskItem task, CompletionEvent completionEvent, CancellationToken cancellationToken = default);

    /// <summary>
    /// Guarda el nuevo estado de la tarea y su evento de historial en una sola transacción,
    /// para que nunca exista una tarea hecha sin su registro (o viceversa).
    /// </summary>
    Task UpdateWithEventAsync(TaskItem task, CompletionEvent completionEvent, CancellationToken cancellationToken = default);
}
