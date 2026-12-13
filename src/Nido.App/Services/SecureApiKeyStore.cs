using System.Reflection;
using Microsoft.Extensions.Logging;
using Nido.Core.Abstractions;

namespace Nido.App.Services;

/// <summary>
/// Clave de Gemini: la que el usuario pegó en Ajustes (guardada con <see cref="ISecureStorage"/>,
/// cifrada con el Android Keystore) o, si no hay, la incluida al compilar.
/// </summary>
public sealed class SecureApiKeyStore(ISecureStorage secureStorage, ILogger<SecureApiKeyStore> logger) : IApiKeyStore
{
    private const string StorageKey = "nido.gemini_api_key";

    // Se lee una vez y se mantiene en memoria: cada turno de voz la necesita.
    private string? _userKey;
    private bool _loaded;

    public async Task<ApiKey?> GetAsync(CancellationToken cancellationToken = default)
    {
        if (!_loaded)
        {
            try
            {
                _userKey = await secureStorage.GetAsync(StorageKey);
            }
            catch (Exception ex)
            {
                // Pasa si Android invalida la clave de cifrado (p. ej. al restaurar el teléfono):
                // el valor ya no se puede leer, así que se borra y el usuario la vuelve a pegar.
                logger.LogWarning(ex, "No se pudo leer la clave guardada; se descarta.");
                secureStorage.Remove(StorageKey);
                _userKey = null;
            }

            _loaded = true;
        }

        if (!string.IsNullOrWhiteSpace(_userKey))
        {
            return new ApiKey(_userKey, ApiKeySource.User);
        }

        return BuildDefaults.GeminiApiKey is { } builtIn ? new ApiKey(builtIn, ApiKeySource.BuildDefault) : null;
    }

    public async Task SaveAsync(string apiKey, CancellationToken cancellationToken = default)
    {
        await secureStorage.SetAsync(StorageKey, apiKey);
        _userKey = apiKey;
        _loaded = true;
    }

    public Task ClearAsync(CancellationToken cancellationToken = default)
    {
        secureStorage.Remove(StorageKey);
        _userKey = null;
        _loaded = true;
        return Task.CompletedTask;
    }
}

/// <summary>
/// Valores opcionales que la compilación incrusta como <see cref="AssemblyMetadataAttribute"/>
/// (ver <c>Nido.App.csproj</c>). Vienen de variables de entorno, p. ej. de secretos de CI;
/// nunca del repositorio.
/// </summary>
internal static class BuildDefaults
{
    public const string GeminiApiKeyMetadata = "Nido.GeminiApiKey";

    public static string? GeminiApiKey { get; } = Read(GeminiApiKeyMetadata);

    private static string? Read(string name) =>
        typeof(BuildDefaults).Assembly
            .GetCustomAttributes<AssemblyMetadataAttribute>()
            .FirstOrDefault(a => a.Key == name)?.Value is { Length: > 0 } value
            ? value.Trim()
            : null;
}
