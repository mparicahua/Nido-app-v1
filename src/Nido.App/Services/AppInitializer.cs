using Microsoft.Extensions.Logging;
using Nido.Infrastructure.Seeding;

namespace Nido.App.Services;

/// <summary>
/// Trabajo de arranque que debe ocurrir una sola vez (migraciones y datos de demostración).
/// Cada ViewModel lo espera antes de cargar datos; la primera llamada hace el trabajo y el resto
/// reutiliza la misma tarea.
/// </summary>
public sealed class AppInitializer
{
    private readonly Lazy<Task> _initialization;

    public AppInitializer(DemoDataSeeder seeder, ILogger<AppInitializer> logger)
    {
        _initialization = new Lazy<Task>(async () =>
        {
            // Fase 0: las pantallas se muestran con datos de ejemplo.
            var seeded = await seeder.SeedIfEmptyAsync();
            if (seeded)
            {
                logger.LogInformation("Datos de demostración cargados.");
            }
        });
    }

    public Task EnsureInitializedAsync() => _initialization.Value;
}
