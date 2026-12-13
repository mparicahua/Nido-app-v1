using SQLite;

namespace Nido.Infrastructure.Persistence.Records;

[Table("task_lists")]
internal sealed class TaskListRecord
{
    [PrimaryKey, Column("id")]
    public Guid Id { get; set; }

    [Column("name")]
    public string Name { get; set; } = string.Empty;

    [Column("icon")]
    public string Icon { get; set; } = string.Empty;

    [Column("color_hex")]
    public string ColorHex { get; set; } = string.Empty;

    [Column("sort_order")]
    public int SortOrder { get; set; }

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
