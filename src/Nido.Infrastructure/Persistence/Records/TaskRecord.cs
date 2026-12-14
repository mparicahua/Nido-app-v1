using SQLite;

namespace Nido.Infrastructure.Persistence.Records;

/// <summary>Fila de la tabla <c>tasks</c>. Es un DTO de persistencia, no una entidad de dominio.</summary>
[Table("tasks")]
internal sealed class TaskRecord
{
    [PrimaryKey, Column("id")]
    public Guid Id { get; set; }

    [Column("list_id")]
    public Guid? ListId { get; set; }

    [Column("title")]
    public string Title { get; set; } = string.Empty;

    [Column("normalized_title")]
    public string NormalizedTitle { get; set; } = string.Empty;

    [Column("notes")]
    public string? Notes { get; set; }

    [Column("due_at")]
    public long? DueAt { get; set; }

    [Column("status")]
    public int Status { get; set; }

    [Column("completed_at")]
    public long? CompletedAt { get; set; }

    [Column("source")]
    public int Source { get; set; }

    /// <summary>Cada cuánto se repite (<c>TaskRepeat</c>); 0 = no se repite.</summary>
    [Column("repeat")]
    public int Repeat { get; set; }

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
