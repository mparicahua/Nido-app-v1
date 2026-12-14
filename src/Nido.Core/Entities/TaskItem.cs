using Nido.Core.Common;

namespace Nido.Core.Entities;

/// <summary>
/// Una tarea o un elemento de lista ("comprar aceite", "llamar al dentista").
/// </summary>
/// <remarks>
/// Las tareas pueden completarse y reabrirse muchas veces (p. ej. el aceite se compra cada mes).
/// El estado actual vive aquí; el historial de cada vez que se marcó como hecha vive en
/// <see cref="CompletionEvent"/>.
/// </remarks>
public sealed class TaskItem : Entity
{
    public const int MaxTitleLength = 200;

    private TaskItem(Guid id, DateTimeOffset createdAt, string title)
        : base(id, createdAt)
    {
        Title = title;
        NormalizedTitle = TextNormalizer.Normalize(title);
    }

    public string Title { get; private set; }

    /// <summary>Título en minúsculas y sin tildes, para búsquedas ("Aceite de oliva" → "aceite de oliva").</summary>
    public string NormalizedTitle { get; private set; }

    public string? Notes { get; private set; }

    public Guid? ListId { get; private set; }

    public DateTimeOffset? DueAt { get; private set; }

    public TaskItemStatus Status { get; private set; }

    public DateTimeOffset? CompletedAt { get; private set; }

    public EntitySource Source { get; private set; }

    /// <summary>Cada cuánto se repite. Al marcarla como hecha se crea la siguiente (<see cref="NextOccurrence"/>).</summary>
    public TaskRepeat Repeat { get; private set; }

    public bool IsDone => Status == TaskItemStatus.Done;

    public static TaskItem Create(
        Guid id,
        string title,
        DateTimeOffset now,
        Guid? listId = null,
        DateTimeOffset? dueAt = null,
        string? notes = null,
        EntitySource source = EntitySource.Manual,
        TaskRepeat repeat = TaskRepeat.None)
    {
        var task = new TaskItem(id, now, ValidateTitle(title))
        {
            ListId = listId,
            DueAt = dueAt,
            Notes = string.IsNullOrWhiteSpace(notes) ? null : notes.Trim(),
            Source = source,
            Status = TaskItemStatus.Pending,
            Repeat = repeat,
        };
        return task;
    }

    /// <summary>
    /// Si la tarea se repite, la siguiente: igual (título, lista, notas) pero pendiente y con la
    /// próxima fecha que toca. Si no se repite, <c>null</c>.
    /// </summary>
    public TaskItem? NextOccurrence(Guid id, DateTimeOffset now, TimeZoneInfo zone)
    {
        if (Repeat == TaskRepeat.None || IsDeleted)
        {
            return null;
        }

        var next = Create(id, Title, now, ListId, TaskRepeatRules.NextDue(DueAt, Repeat, now, zone), Notes, Source, Repeat);
        return next;
    }

    /// <summary>Cambia cada cuánto se repite (con <see cref="TaskRepeat.None"/> deja de repetirse).</summary>
    public void SetRepeat(TaskRepeat repeat, DateTimeOffset now)
    {
        EnsureNotDeleted();
        Repeat = repeat;
        Touch(now);
    }

    /// <summary>
    /// Marca la tarea como hecha y devuelve el evento de historial correspondiente.
    /// </summary>
    public CompletionEvent Complete(Guid eventId, DateTimeOffset now, EntitySource source = EntitySource.Manual)
    {
        EnsureNotDeleted();
        if (IsDone)
        {
            throw new DomainException($"La tarea \"{Title}\" ya está hecha.");
        }

        Status = TaskItemStatus.Done;
        CompletedAt = now;
        Touch(now);
        return CompletionEvent.Completed(eventId, this, now, source);
    }

    /// <summary>
    /// Vuelve a dejar la tarea pendiente (p. ej. "se acabó el aceite otra vez").
    /// </summary>
    public CompletionEvent Reopen(Guid eventId, DateTimeOffset now, EntitySource source = EntitySource.Manual)
    {
        EnsureNotDeleted();
        if (!IsDone)
        {
            throw new DomainException($"La tarea \"{Title}\" ya está pendiente.");
        }

        Status = TaskItemStatus.Pending;
        CompletedAt = null;
        Touch(now);
        return CompletionEvent.Reopened(eventId, this, now, source);
    }

    public void Rename(string title, DateTimeOffset now)
    {
        EnsureNotDeleted();
        Title = ValidateTitle(title);
        NormalizedTitle = TextNormalizer.Normalize(Title);
        Touch(now);
    }

    public void Reschedule(DateTimeOffset? dueAt, DateTimeOffset now)
    {
        EnsureNotDeleted();
        DueAt = dueAt;
        Touch(now);
    }

    public void MoveToList(Guid? listId, DateTimeOffset now)
    {
        EnsureNotDeleted();
        ListId = listId;
        Touch(now);
    }

    /// <summary>Reconstruye una tarea desde almacenamiento sin aplicar reglas de creación.</summary>
    public static TaskItem Rehydrate(
        Guid id,
        string title,
        string? notes,
        Guid? listId,
        DateTimeOffset? dueAt,
        TaskItemStatus status,
        DateTimeOffset? completedAt,
        EntitySource source,
        DateTimeOffset createdAt,
        DateTimeOffset updatedAt,
        DateTimeOffset? deletedAt,
        TaskRepeat repeat = TaskRepeat.None)
    {
        var task = new TaskItem(id, createdAt, title)
        {
            Notes = notes,
            ListId = listId,
            DueAt = dueAt,
            Status = status,
            CompletedAt = completedAt,
            Source = source,
            Repeat = repeat,
        };
        task.RestoreAudit(createdAt, updatedAt, deletedAt);
        return task;
    }

    private void EnsureNotDeleted()
    {
        if (IsDeleted)
        {
            throw new DomainException($"La tarea \"{Title}\" fue eliminada.");
        }
    }

    private static string ValidateTitle(string title)
    {
        if (string.IsNullOrWhiteSpace(title))
        {
            throw new DomainException("La tarea necesita un título.");
        }

        var trimmed = title.Trim();
        if (trimmed.Length > MaxTitleLength)
        {
            throw new DomainException($"El título no puede superar {MaxTitleLength} caracteres.");
        }

        return trimmed;
    }
}
