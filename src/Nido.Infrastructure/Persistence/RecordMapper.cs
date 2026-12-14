using Nido.Core.Entities;
using Nido.Infrastructure.Persistence.Records;

namespace Nido.Infrastructure.Persistence;

/// <summary>Traduce entre entidades de dominio y filas de SQLite.</summary>
internal static class RecordMapper
{
    public static long ToUnixMs(this DateTimeOffset value) => value.ToUnixTimeMilliseconds();

    public static long? ToUnixMs(this DateTimeOffset? value) => value?.ToUnixTimeMilliseconds();

    public static DateTimeOffset FromUnixMs(long value) => DateTimeOffset.FromUnixTimeMilliseconds(value);

    public static DateTimeOffset? FromUnixMs(long? value) => value is { } v ? DateTimeOffset.FromUnixTimeMilliseconds(v) : null;

    public static TaskRecord ToRecord(this TaskItem task) => new()
    {
        Id = task.Id,
        ListId = task.ListId,
        Title = task.Title,
        NormalizedTitle = task.NormalizedTitle,
        Notes = task.Notes,
        DueAt = task.DueAt.ToUnixMs(),
        Status = (int)task.Status,
        CompletedAt = task.CompletedAt.ToUnixMs(),
        Source = (int)task.Source,
        Repeat = (int)task.Repeat,
        CreatedAt = task.CreatedAt.ToUnixMs(),
        UpdatedAt = task.UpdatedAt.ToUnixMs(),
        DeletedAt = task.DeletedAt.ToUnixMs(),
    };

    public static TaskItem ToEntity(this TaskRecord r) => TaskItem.Rehydrate(
        r.Id,
        r.Title,
        r.Notes,
        r.ListId,
        FromUnixMs(r.DueAt),
        (TaskItemStatus)r.Status,
        FromUnixMs(r.CompletedAt),
        (EntitySource)r.Source,
        FromUnixMs(r.CreatedAt),
        FromUnixMs(r.UpdatedAt),
        FromUnixMs(r.DeletedAt),
        (TaskRepeat)r.Repeat);

    public static TaskListRecord ToRecord(this TaskList list) => new()
    {
        Id = list.Id,
        Name = list.Name,
        Icon = list.Icon,
        ColorHex = list.ColorHex,
        SortOrder = list.SortOrder,
        CreatedAt = list.CreatedAt.ToUnixMs(),
        UpdatedAt = list.UpdatedAt.ToUnixMs(),
        DeletedAt = list.DeletedAt.ToUnixMs(),
    };

    public static TaskList ToEntity(this TaskListRecord r) => TaskList.Rehydrate(
        r.Id,
        r.Name,
        r.Icon,
        r.ColorHex,
        r.SortOrder,
        FromUnixMs(r.CreatedAt),
        FromUnixMs(r.UpdatedAt),
        FromUnixMs(r.DeletedAt));

    public static CompletionEventRecord ToRecord(this CompletionEvent e) => new()
    {
        Id = e.Id,
        TaskId = e.TaskId,
        ListId = e.ListId,
        Kind = (int)e.Kind,
        TitleSnapshot = e.TitleSnapshot,
        NormalizedTitle = e.NormalizedTitle,
        OccurredAt = e.OccurredAt.ToUnixMs(),
        Source = (int)e.Source,
        CreatedAt = e.CreatedAt.ToUnixMs(),
        UpdatedAt = e.UpdatedAt.ToUnixMs(),
        DeletedAt = e.DeletedAt.ToUnixMs(),
    };

    public static CompletionEvent ToEntity(this CompletionEventRecord r) => CompletionEvent.Rehydrate(
        r.Id,
        r.TaskId,
        r.ListId,
        (CompletionEventKind)r.Kind,
        r.TitleSnapshot,
        FromUnixMs(r.OccurredAt),
        (EntitySource)r.Source,
        FromUnixMs(r.CreatedAt),
        FromUnixMs(r.UpdatedAt),
        FromUnixMs(r.DeletedAt));

    public static MemoryNoteRecord ToRecord(this MemoryNote n) => new()
    {
        Id = n.Id,
        Content = n.Content,
        NormalizedContent = n.NormalizedContent,
        Source = (int)n.Source,
        CreatedAt = n.CreatedAt.ToUnixMs(),
        UpdatedAt = n.UpdatedAt.ToUnixMs(),
        DeletedAt = n.DeletedAt.ToUnixMs(),
    };

    public static MemoryNote ToEntity(this MemoryNoteRecord r) => MemoryNote.Rehydrate(
        r.Id,
        r.Content,
        (EntitySource)r.Source,
        FromUnixMs(r.CreatedAt),
        FromUnixMs(r.UpdatedAt),
        FromUnixMs(r.DeletedAt));

    /// <summary>Escapa comodines de LIKE para buscar el texto literal.</summary>
    public static string ToLikeContains(string term) =>
        "%" + term.Replace(@"\", @"\\", StringComparison.Ordinal)
                  .Replace("%", @"\%", StringComparison.Ordinal)
                  .Replace("_", @"\_", StringComparison.Ordinal) + "%";
}
