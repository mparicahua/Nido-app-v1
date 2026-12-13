using Nido.Infrastructure.Persistence.Migrations;
using SQLite;

namespace Nido.Infrastructure.Persistence;

/// <summary>
/// Punto único de acceso a SQLite. Abre la conexión de forma perezosa y aplica las migraciones
/// pendientes la primera vez que alguien la pide.
/// </summary>
public sealed class NidoDatabase : IAsyncDisposable
{
    private const SQLiteOpenFlags OpenFlags =
        SQLiteOpenFlags.ReadWrite | SQLiteOpenFlags.Create | SQLiteOpenFlags.SharedCache | SQLiteOpenFlags.FullMutex;

    private readonly NidoDatabaseOptions _options;
    private readonly SemaphoreSlim _initLock = new(1, 1);
    private SQLiteAsyncConnection? _connection;

    public NidoDatabase(NidoDatabaseOptions options)
    {
        ArgumentNullException.ThrowIfNull(options);
        _options = options;
    }

    public async Task<SQLiteAsyncConnection> GetConnectionAsync(CancellationToken cancellationToken = default)
    {
        if (_connection is not null)
        {
            return _connection;
        }

        await _initLock.WaitAsync(cancellationToken);
        try
        {
            if (_connection is null)
            {
                var connection = new SQLiteAsyncConnection(_options.DatabasePath, OpenFlags, storeDateTimeAsTicks: true);
                await connection.EnableWriteAheadLoggingAsync();
                await SchemaMigrator.MigrateAsync(connection);
                _connection = connection;
            }

            return _connection;
        }
        finally
        {
            _initLock.Release();
        }
    }

    public async ValueTask DisposeAsync()
    {
        if (_connection is not null)
        {
            await _connection.CloseAsync();
            _connection = null;
        }

        _initLock.Dispose();
    }
}
