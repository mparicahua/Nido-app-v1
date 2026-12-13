using Nido.Core.Abstractions;
using Nido.Core.Common;
using Nido.Core.Entities;

namespace Nido.Core.UseCases.Assistant;

/// <summary>Resultado de guardar una propuesta confirmada.</summary>
/// <param name="Created">Tareas pendientes creadas.</param>
/// <param name="Completed">Cosas marcadas como hechas (existentes o nuevas).</param>
/// <param name="Skipped">Tareas que ya no estaban pendientes (otro cambio llegó antes).</param>
public sealed record ProposalResult(int Created, int Completed, int Skipped)
{
    /// <summary>Resumen para mostrar o decir: "Listo: guardé 2 tareas y marqué 1 como hecha.".</summary>
    public string Summary
    {
        get
        {
            var parts = new List<string>();
            if (Created > 0)
            {
                parts.Add(Created == 1 ? "guardé 1 tarea" : $"guardé {Created} tareas");
            }

            if (Completed > 0)
            {
                parts.Add(Completed == 1 ? "marqué 1 como hecha" : $"marqué {Completed} como hechas");
            }

            var text = parts.Count == 0 ? "No guardé nada" : $"Listo: {string.Join(" y ", parts)}";
            if (Skipped > 0)
            {
                text += Skipped == 1 ? " (1 ya no estaba pendiente)" : $" ({Skipped} ya no estaban pendientes)";
            }

            return text + ".";
        }
    }
}

/// <summary>
/// Guarda lo que el usuario confirmó de una <see cref="TaskProposal"/>: crea tareas, marca como hechas
/// las existentes y registra como hechas las nuevas (tarea + evento en una sola transacción).
/// </summary>
public sealed class ApplyTaskProposalUseCase(ITaskRepository tasks, ITaskListRepository lists, TimeProvider timeProvider)
{
    /// <param name="items">Elementos confirmados (el usuario pudo editar títulos o quitar algunos).</param>
    public async Task<ProposalResult> ExecuteAsync(IEnumerable<ProposedTask> items, EntitySource source, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(items);

        int created = 0, completed = 0, skipped = 0;
        foreach (var item in items)
        {
            var now = timeProvider.GetUtcNow();
            switch (item.Kind)
            {
                case ProposedTaskKind.Create:
                {
                    var listId = await ExistingListIdAsync(item.ListId, cancellationToken);
                    var task = TaskItem.Create(IdGenerator.NewId(timeProvider), item.Title, now, listId, item.DueAt, source: source);
                    await tasks.AddAsync(task, cancellationToken);
                    created++;
                    break;
                }

                case ProposedTaskKind.CompleteExisting:
                {
                    var task = item.TaskId is { } id ? await tasks.GetByIdAsync(id, cancellationToken) : null;
                    if (task is null || task.IsDone)
                    {
                        skipped++;
                        break;
                    }

                    var completion = task.Complete(IdGenerator.NewId(timeProvider), now, source);
                    await tasks.UpdateWithEventAsync(task, completion, cancellationToken);
                    completed++;
                    break;
                }

                case ProposedTaskKind.LogDoneNew:
                {
                    var listId = await ExistingListIdAsync(item.ListId, cancellationToken);
                    var task = TaskItem.Create(IdGenerator.NewId(timeProvider), item.Title, now, listId, source: source);
                    var completion = task.Complete(IdGenerator.NewId(timeProvider), now, source);
                    await tasks.AddWithEventAsync(task, completion, cancellationToken);
                    completed++;
                    break;
                }

                default:
                    throw new ArgumentOutOfRangeException(nameof(items), item.Kind, "Tipo de elemento desconocido.");
            }
        }

        return new ProposalResult(created, completed, skipped);
    }

    /// <summary>La lista pudo borrarse entre la propuesta y la confirmación: en ese caso, sin lista.</summary>
    private async Task<Guid?> ExistingListIdAsync(Guid? listId, CancellationToken cancellationToken) =>
        listId is { } id && await lists.GetByIdAsync(id, cancellationToken) is not null ? id : null;
}
