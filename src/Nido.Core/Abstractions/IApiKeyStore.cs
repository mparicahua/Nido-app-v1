namespace Nido.Core.Abstractions;

/// <summary>
/// Almacén seguro de la clave del modelo de lenguaje (Gemini). La clave la pega el usuario en
/// Ajustes; nunca está en el repositorio, en el CI ni en el APK.
/// </summary>
/// <remarks>En la app se implementa con <c>SecureStorage</c> (Android Keystore).</remarks>
public interface IApiKeyStore
{
    Task<string?> GetAsync(CancellationToken cancellationToken = default);

    Task SaveAsync(string apiKey, CancellationToken cancellationToken = default);

    Task ClearAsync(CancellationToken cancellationToken = default);
}
