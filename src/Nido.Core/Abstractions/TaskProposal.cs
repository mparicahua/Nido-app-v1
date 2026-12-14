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

    /// <summary>Cambiar título, lista o fecha de una tarea que ya existe.</summary>
    Update = 3,

    /// <summary>Borrar una tarea que ya existe.</summary>
    Delete = 4,
}

/// <summary>Un elemento que el asistente propone guardar.</summary>
/// <param name="Title">Título; para <see cref="ProposedTaskKind.Update"/>, el título nuevo.</param>
/// <param name="TaskId">Tarea existente (para completar, cambiar o borrar).</param>
/// <param name="ListName">Nombre de la lista resuelta, para mostrarlo.</param>
/// <param name="DueAt">Fecha límite; para <see cref="ProposedTaskKind.Update"/>, la que tendrá la tarea.</param>
/// <param name="PreviousTitle">Para <see cref="ProposedTaskKind.Update"/>: el título antes del cambio, para mostrarlo.</param>
/// <param name="Repeat">Cada cuánto se repite; <c>null</c> = no se repite (o, al cambiar una tarea, no cambia).</param>
public sealed record ProposedTask(
    ProposedTaskKind Kind,
    string Title,
    Guid? TaskId = null,
    Guid? ListId = null,
    string? ListName = null,
    DateTimeOffset? DueAt = null,
    string? PreviousTitle = null,
    TaskRepeat? Repeat = null);

/// <summary>
/// Cambios que el asistente entendió y que esperan la confirmación del usuario
/// ("Entendí 3 tareas") antes de escribirse.
/// </summary>
public sealed record TaskProposal(AssistantIntent Intent, IReadOnlyList<ProposedTask> Items, EntitySource Source);
