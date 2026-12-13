namespace Nido.Infrastructure.Persistence;

public sealed class NidoDatabaseOptions
{
    public const string DefaultFileName = "nido.db3";

    /// <summary>Ruta absoluta del archivo SQLite (en la app: <c>FileSystem.AppDataDirectory</c>).</summary>
    public required string DatabasePath { get; init; }
}
