namespace Nido.Core.Common;

/// <summary>
/// Genera UUID v7: únicos entre dispositivos y ordenados por tiempo, lo que mantiene
/// compactos los índices tanto en SQLite como en Postgres (Supabase).
/// </summary>
public static class IdGenerator
{
    public static Guid NewId(TimeProvider timeProvider)
    {
        ArgumentNullException.ThrowIfNull(timeProvider);
        return Guid.CreateVersion7(timeProvider.GetUtcNow());
    }
}
