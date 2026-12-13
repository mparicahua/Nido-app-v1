using Nido.Core.Common;

namespace Nido.Core.Entities;

/// <summary>
/// Registro inmutable (append-only) de cada vez que una tarea se marcó como hecha o se reabrió.
/// </summary>
/// <remarks>
/// Es la fuente para responder preguntas como "¿ya compré aceite?" o "¿cuándo regué las plantas?".
/// Guarda una copia del título en el momento del evento para que la respuesta siga siendo
/// correcta aunque la tarea se renombre o se elimine después.
/// </remarks>
public sealed class CompletionEvent : Entity
{
    private CompletionEvent(
        Guid id,
        Guid taskId,
        Guid? listId,
        CompletionEventKind kind,
        string titleSnapshot,
        DateTimeOffset occurredAt,
        EntitySource source)
        : base(id, occurredAt)
    {
        TaskId = taskId;
        ListId = listId;
        Kind = kind;
        TitleSnapshot = titleSnapshot;
        NormalizedTitle = TextNormalizer.Normalize(titleSnapshot);
        OccurredAt = occurredAt;
        Source = source;
    }

    public Guid TaskId { get; }

    public Guid? ListId { get; }

    public CompletionEventKind Kind { get; }

    public string TitleSnapshot { get; }

    public string NormalizedTitle { get; }

    /// <summary>Momento en que ocurrió el hecho (no necesariamente cuando se sincronizó).</summary>
    public DateTimeOffset OccurredAt { get; }

    public EntitySource Source { get; }

    internal static CompletionEvent Completed(Guid id, TaskItem task, DateTimeOffset now, EntitySource source) =>
        new(id, task.Id, task.ListId, CompletionEventKind.Completed, task.Title, now, source);

    internal static CompletionEvent Reopened(Guid id, TaskItem task, DateTimeOffset now, EntitySource source) =>
        new(id, task.Id, task.ListId, CompletionEventKind.Reopened, task.Title, now, source);

    public static CompletionEvent Rehydrate(
        Guid id,
        Guid taskId,
        Guid? listId,
        CompletionEventKind kind,
        string titleSnapshot,
        DateTimeOffset occurredAt,
        EntitySource source,
        DateTimeOffset createdAt,
        DateTimeOffset updatedAt,
        DateTimeOffset? deletedAt)
    {
        var evt = new CompletionEvent(id, taskId, listId, kind, titleSnapshot, occurredAt, source);
        evt.RestoreAudit(createdAt, updatedAt, deletedAt);
        return evt;
    }
}
