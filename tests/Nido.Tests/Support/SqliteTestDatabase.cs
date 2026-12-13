using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Time.Testing;
using Nido.Infrastructure;
using Nido.Infrastructure.Persistence;

namespace Nido.Tests.Support;

/// <summary>
/// Base de datos SQLite real en un archivo temporal, con el mismo cableado de DI que usa la app.
/// Se elimina al terminar cada prueba.
/// </summary>
public sealed class SqliteTestDatabase : IAsyncDisposable
{
    private readonly ServiceProvider _services;

    public SqliteTestDatabase(FakeTimeProvider? clock = null)
    {
        Path = System.IO.Path.Combine(System.IO.Path.GetTempPath(), $"nido-test-{Guid.NewGuid():N}.db3");
        Clock = clock ?? TestClock.Create();

        _services = new ServiceCollection()
            .AddSingleton<TimeProvider>(Clock)
            .AddNidoInfrastructure(Path)
            .BuildServiceProvider();
    }

    public string Path { get; }

    public FakeTimeProvider Clock { get; }

    public T Get<T>()
        where T : notnull => _services.GetRequiredService<T>();

    public NidoDatabase Database => Get<NidoDatabase>();

    public async ValueTask DisposeAsync()
    {
        await _services.DisposeAsync();
        foreach (var suffix in new[] { string.Empty, "-wal", "-shm" })
        {
            var file = Path + suffix;
            if (File.Exists(file))
            {
                File.Delete(file);
            }
        }
    }
}
