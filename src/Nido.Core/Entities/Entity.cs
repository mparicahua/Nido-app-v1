namespace Nido.Core.Entities;

/// <summary>
/// Base de toda entidad persistente y sincronizable.
/// </summary>
/// <remarks>
/// <list type="bullet">
/// <item><see cref="Id"/> es un UUID v7 (ordenado por tiempo) generado en el dispositivo,
/// así una fila creada sin conexión conserva su identidad al subir a Supabase.</item>
/// <item><see cref="UpdatedAt"/> se usa como marca de agua y para resolver conflictos (last-write-wins).</item>
/// <item>Nunca se borra una fila: <see cref="DeletedAt"/> marca el borrado lógico para que
/// la eliminación también se propague al sincronizar.</item>
/// </list>
/// </remarks>
public abstract class Entity
{
    protected Entity(Guid id, DateTimeOffset createdAt)
    {
        if (id == Guid.Empty)
        {
            throw new DomainException("El identificador no puede ser vacío.");
        }

        Id = id;
        CreatedAt = createdAt;
        UpdatedAt = createdAt;
    }

    public Guid Id { get; }

    public DateTimeOffset CreatedAt { get; private set; }

    public DateTimeOffset UpdatedAt { get; private set; }

    public DateTimeOffset? DeletedAt { get; private set; }

    public bool IsDeleted => DeletedAt is not null;

    /// <summary>Marca la entidad como borrada (borrado lógico). Es idempotente.</summary>
    public void SoftDelete(DateTimeOffset now)
    {
        if (IsDeleted)
        {
            return;
        }

        DeletedAt = now;
        Touch(now);
    }

    /// <summary>Registra una modificación. Toda mutación del dominio debe pasar por aquí.</summary>
    protected void Touch(DateTimeOffset now) => UpdatedAt = now > UpdatedAt ? now : UpdatedAt;

    /// <summary>
    /// Restaura los metadatos de auditoría al reconstruir la entidad desde almacenamiento.
    /// Solo debe usarlo la capa de infraestructura.
    /// </summary>
    private protected void RestoreAudit(DateTimeOffset createdAt, DateTimeOffset updatedAt, DateTimeOffset? deletedAt)
    {
        CreatedAt = createdAt;
        UpdatedAt = updatedAt;
        DeletedAt = deletedAt;
    }
}
