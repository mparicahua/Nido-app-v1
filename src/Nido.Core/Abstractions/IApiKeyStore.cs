namespace Nido.Core.Abstractions;

/// <summary>De dónde sale la clave que se está usando.</summary>
public enum ApiKeySource
{
    None = 0,

    /// <summary>Clave por defecto incluida al compilar (secreto de CI <c>GEMINI_API_KEY</c>).</summary>
    BuildDefault = 1,

    /// <summary>Clave que el usuario pegó en Ajustes; tiene prioridad sobre la de compilación.</summary>
    User = 2,
}

/// <summary>Clave efectiva y su origen.</summary>
public sealed record ApiKey(string Value, ApiKeySource Source);

/// <summary>
/// Clave del modelo de lenguaje (Gemini). Nunca está en el repositorio: puede venir de la
/// compilación (secreto de CI) o pegarla el usuario en Ajustes, y la del usuario gana.
/// </summary>
/// <remarks>En la app se implementa con <c>SecureStorage</c> (Android Keystore).</remarks>
public interface IApiKeyStore
{
    /// <summary>La clave que debe usarse ahora, o <c>null</c> si no hay ninguna.</summary>
    Task<ApiKey?> GetAsync(CancellationToken cancellationToken = default);

    /// <summary>Guarda la clave del usuario.</summary>
    Task SaveAsync(string apiKey, CancellationToken cancellationToken = default);

    /// <summary>Borra la clave del usuario; si hay una de compilación, se vuelve a usar esa.</summary>
    Task ClearAsync(CancellationToken cancellationToken = default);
}
