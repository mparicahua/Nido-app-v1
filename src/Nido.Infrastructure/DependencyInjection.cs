using Microsoft.Extensions.DependencyInjection;
using Nido.Core.Abstractions;
using Nido.Infrastructure.Persistence;
using Nido.Infrastructure.Persistence.Repositories;
using Nido.Infrastructure.Seeding;

namespace Nido.Infrastructure;

public static class DependencyInjection
{
    /// <summary>Registra SQLite y los repositorios que implementan los puertos de Nido.Core.</summary>
    public static IServiceCollection AddNidoInfrastructure(this IServiceCollection services, string databasePath)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(databasePath);

        services.AddSingleton(new NidoDatabaseOptions { DatabasePath = databasePath });
        services.AddSingleton<NidoDatabase>();

        services.AddSingleton<ITaskRepository, SqliteTaskRepository>();
        services.AddSingleton<ITaskListRepository, SqliteTaskListRepository>();
        services.AddSingleton<ICompletionHistoryRepository, SqliteCompletionHistoryRepository>();
        services.AddSingleton<IMemoryNoteRepository, SqliteMemoryNoteRepository>();

        services.AddSingleton<DemoDataSeeder>();
        return services;
    }
}
