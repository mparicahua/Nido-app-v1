using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;
using Nido.Core.Abstractions;
using Nido.Infrastructure.Assistant;
using Nido.Infrastructure.Persistence;
using Nido.Infrastructure.Persistence.Repositories;
using Nido.Infrastructure.Seeding;

namespace Nido.Infrastructure;

public static class DependencyInjection
{
    /// <summary>
    /// Registra SQLite, los repositorios y el intérprete con Gemini que implementan los puertos de Nido.Core.
    /// </summary>
    /// <remarks>
    /// El intérprete necesita un <see cref="IApiKeyStore"/>, que registra la app (la clave vive en el teléfono).
    /// </remarks>
    public static IServiceCollection AddNidoInfrastructure(
        this IServiceCollection services,
        string databasePath,
        Action<GeminiOptions>? configureGemini = null)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(databasePath);

        services.AddSingleton(new NidoDatabaseOptions { DatabasePath = databasePath });
        services.AddSingleton<NidoDatabase>();

        services.AddSingleton<ITaskRepository, SqliteTaskRepository>();
        services.AddSingleton<ITaskListRepository, SqliteTaskListRepository>();
        services.AddSingleton<ICompletionHistoryRepository, SqliteCompletionHistoryRepository>();
        services.AddSingleton<IMemoryNoteRepository, SqliteMemoryNoteRepository>();

        var geminiOptions = new GeminiOptions();
        configureGemini?.Invoke(geminiOptions);
        services.AddSingleton(geminiOptions);

        // Un único HttpClient para toda la vida de la app (reutiliza conexiones). El tiempo límite
        // lo controla cada petición.
        var http = new HttpClient { Timeout = Timeout.InfiniteTimeSpan };
        services.AddSingleton<IUtteranceInterpreter>(provider => new GeminiUtteranceInterpreter(
            http,
            provider.GetRequiredService<IApiKeyStore>(),
            provider.GetRequiredService<GeminiOptions>(),
            provider.GetService<ILogger<GeminiUtteranceInterpreter>>() ?? NullLogger<GeminiUtteranceInterpreter>.Instance));

        // Capturar desde una foto: Gemini lee la nota (solo cuando el usuario toma o elige una foto).
        services.AddSingleton<INoteReader>(provider => new GeminiNoteReader(
            http,
            provider.GetRequiredService<IApiKeyStore>(),
            provider.GetRequiredService<GeminiOptions>(),
            provider.GetService<ILogger<GeminiNoteReader>>() ?? NullLogger<GeminiNoteReader>.Instance));

        services.AddSingleton<DemoDataSeeder>();
        return services;
    }
}
