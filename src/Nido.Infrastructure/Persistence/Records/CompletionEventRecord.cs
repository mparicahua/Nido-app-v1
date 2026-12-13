using SQLite;

namespace Nido.Infrastructure.Persistence.Records;

[Table("completion_events")]
internal sealed class CompletionEventRecord
{
    [PrimaryKey, Column("id")]
    public Guid Id { get; set; }

    [Column("task_id")]
    public Guid TaskId { get; set; }

    [Column("list_id")]
    public Guid? ListId { get; set; }

    [Column("kind")]
    public int Kind { get; set; }

    [Column("title_snapshot")]
    public string TitleSnapshot { get; set; } = string.Empty;

    [Column("normalized_title")]
    public string NormalizedTitle { get; set; } = string.Empty;

    [Column("occurred_at")]
    public long OccurredAt { get; set; }

    [Column("source")]
    public int Source { get; set; }

    [Column("created_at")]
    public long CreatedAt { get; set; }

    [Column("updated_at")]
    public long UpdatedAt { get; set; }

    [Column("deleted_at")]
    public long? DeletedAt { get; set; }

    /// <summary>Pendiente de sincronizar. Toda escritura local lo deja en <c>true</c>.</summary>
    [Column("is_dirty")]
    public bool IsDirty { get; set; } = true;
}
