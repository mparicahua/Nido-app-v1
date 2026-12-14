namespace Nido.Api;

/// <summary>
/// Configuración del intermediario (sección <c>Nido</c>). Los secretos no van en <c>appsettings.json</c>:
/// se dan con variables de entorno (<c>Nido__AccessToken</c>, <c>Nido__GeminiApiKey</c>) o con
/// <c>dotnet user-secrets</c> en desarrollo.
/// </summary>
public sealed class NidoApiOptions
{
    public const string Section = "Nido";

    /// <summary>Modelo permitido si la configuración no da ninguno.</summary>
    public const string DefaultModel = "gemini-flash-latest";

    /// <summary>Token que la app manda en lugar de la clave de Gemini.</summary>
    public string AccessToken { get; set; } = string.Empty;

    /// <summary>La clave real de Gemini. Solo la conoce el servidor.</summary>
    public string GeminiApiKey { get; set; } = string.Empty;

    /// <summary>Base de la API REST de Gemini.</summary>
    public Uri GeminiEndpoint { get; set; } = new("https://generativelanguage.googleapis.com/v1beta/");

    /// <summary>Modelos que se pueden pedir; vacío equivale a <see cref="DefaultModel"/>.</summary>
    public IList<string> AllowedModels { get; } = [];

    /// <summary>Peticiones por minuto para todo el servidor (un solo usuario: la app de Mharco).</summary>
    public int RequestsPerMinute { get; set; } = 30;

    public bool IsConfigured =>
        !string.IsNullOrWhiteSpace(AccessToken) && !string.IsNullOrWhiteSpace(GeminiApiKey);

    public bool IsModelAllowed(string model) =>
        AllowedModels.Count == 0
            ? string.Equals(model, DefaultModel, StringComparison.Ordinal)
            : AllowedModels.Contains(model, StringComparer.Ordinal);
}
