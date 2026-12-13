using Microsoft.Extensions.Logging;
using Nido.Core.Abstractions;

namespace Nido.App.Services;

/// <summary>
/// Guarda la clave de Gemini con <see cref="ISecureStorage"/> (en Android, cifrada con una clave del
/// Android Keystore). La clave nunca sale del teléfono salvo hacia la API de Gemini.
/// </summary>
public sealed class SecureApiKeyStore(ISecureStorage secureStorage, ILogger<SecureApiKeyStore> logger) : IApiKeyStore
{
    private const string StorageKey = "nido.gemini_api_key";

    // Se lee una vez y se mantiene en memoria: cada turno de voz la necesita.
    private string? _cached;
    private bool _loaded;

    public async Task<string?> GetAsync(CancellationToken cancellationToken = default)
    {
        if (_loaded)
        {
            return _cached;
        }

        try
        {
            _cached = await secureStorage.GetAsync(StorageKey);
        }
        catch (Exception ex)
        {
            // Pasa si Android invalida la clave de cifrado (p. ej. al restaurar el teléfono):
            // el valor ya no se puede leer, así que se borra y el usuario la vuelve a pegar.
            logger.LogWarning(ex, "No se pudo leer la clave guardada; se descarta.");
            secureStorage.Remove(StorageKey);
            _cached = null;
        }

        _loaded = true;
        return _cached;
    }

    public async Task SaveAsync(string apiKey, CancellationToken cancellationToken = default)
    {
        await secureStorage.SetAsync(StorageKey, apiKey);
        _cached = apiKey;
        _loaded = true;
    }

    public Task ClearAsync(CancellationToken cancellationToken = default)
    {
        secureStorage.Remove(StorageKey);
        _cached = null;
        _loaded = true;
        return Task.CompletedTask;
    }
}
