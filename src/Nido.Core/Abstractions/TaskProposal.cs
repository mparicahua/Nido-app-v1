using Nido.Core.Entities;

namespace Nido.Core.Abstractions;

/// <summary>Qué se hará con un elemento propuesto al confirmarlo.</summary>
public enum ProposedTaskKind
{
    /// <summary>Crear una tarea pendiente.</summary>
    Create = 0,

    /// <summary>Marcar como hecha una tarea pendiente que ya existe.</summary>
    CompleteExisting = 1,

    /// <summary>Registrar como hecho algo que no estaba en la lista (se crea ya hecho).</summary>
    LogDoneNew = 2,
}

/// <summary>Un elemento que el asistente propone guardar.</summary>
/// <param name="TaskId">Tarea existente (solo para <see cref="ProposedTaskKind.CompleteExisting"/>).</param>
/// <param name="ListName">Nombre de la lista resuelta, para mostrarlo.</param>
public sealed record ProposedTask(
    ProposedTaskKind Kind,
    string Title,
    Guid? TaskId = null,
    Guid? ListId = null,
    string? ListName = null,
    DateTimeOffset? DueAt = null);

/// <summary>
/// Cambios que el asistente entendió y que esperan la confirmación del usuario
/// ("Entendí 3 tareas") antes de escribirse.
/// </summary>
public sealed record TaskProposal(AssistantIntent Intent, IReadOnlyList<ProposedTask> Items, EntitySource Source);
