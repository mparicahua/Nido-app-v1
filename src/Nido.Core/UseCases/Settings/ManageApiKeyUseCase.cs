using Nido.Core.Abstractions;
using Nido.Core.Entities;

namespace Nido.Core.UseCases.Settings;

/// <param name="IsConfigured">Si hay una clave guardada.</param>
/// <param name="Hint">Final de la clave para reconocerla sin mostrarla ("••••3xQ9").</param>
public sealed record ApiKeyStatus(bool IsConfigured, string? Hint);

/// <summary>Consulta, guarda y borra la clave de Gemini que el usuario pega en Ajustes.</summary>
public sealed class ManageApiKeyUseCase(IApiKeyStore store)
{
    public const int MinLength = 20;
    public const int MaxLength = 200;

    private const int VisibleChars = 4;

    public async Task<ApiKeyStatus> GetStatusAsync(CancellationToken cancellationToken = default)
    {
        var key = await store.GetAsync(cancellationToken);
        return string.IsNullOrEmpty(key)
            ? new ApiKeyStatus(false, null)
            : new ApiKeyStatus(true, $"••••{key[^Math.Min(VisibleChars, key.Length)..]}");
    }

    /// <exception cref="DomainException">Si el texto no parece una clave.</exception>
    public async Task<ApiKeyStatus> SaveAsync(string apiKey, CancellationToken cancellationToken = default)
    {
        var key = apiKey?.Trim() ?? string.Empty;
        if (key.Length is < MinLength or > MaxLength || key.Any(c => char.IsWhiteSpace(c) || char.IsControl(c)))
        {
            throw new DomainException("Eso no parece una clave de API. Cópiala completa desde Google AI Studio.");
        }

        await store.SaveAsync(key, cancellationToken);
        return await GetStatusAsync(cancellationToken);
    }

    public async Task<ApiKeyStatus> RemoveAsync(CancellationToken cancellationToken = default)
    {
        await store.ClearAsync(cancellationToken);
        return new ApiKeyStatus(false, null);
    }
}
