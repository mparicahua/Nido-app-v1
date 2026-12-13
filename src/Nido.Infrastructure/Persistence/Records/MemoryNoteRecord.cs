using SQLite;

namespace Nido.Infrastructure.Persistence.Records;

[Table("memory_notes")]
internal sealed class MemoryNoteRecord
{
    [PrimaryKey, Column("id")]
    public Guid Id { get; set; }

    [Column("content")]
    public string Content { get; set; } = string.Empty;

    [Column("normalized_content")]
    public string NormalizedContent { get; set; } = string.Empty;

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
