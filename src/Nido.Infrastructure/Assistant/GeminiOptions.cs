namespace Nido.Infrastructure.Assistant;

/// <summary>Configuración del intérprete con Gemini. No incluye la clave: esa la guarda el usuario en el teléfono.</summary>
public sealed class GeminiOptions
{
    /// <summary>Base de la API REST de Gemini (Google AI Studio).</summary>
    public Uri Endpoint { get; set; } = new("https://generativelanguage.googleapis.com/v1beta/");

    /// <summary>
    /// Modelo a usar. El alias <c>-latest</c> apunta siempre al Flash vigente, así la app no se queda
    /// con un modelo retirado; si se necesita fijarlo, se cambia aquí.
    /// </summary>
    public string Model { get; set; } = "gemini-flash-latest";

    /// <summary>
    /// Tiempo máximo de espera: en una conversación por voz, más que esto se siente roto. Desde que la
    /// petición lleva la conversación reciente y todas las intenciones, 10 s se quedaba corto.
    /// </summary>
    public TimeSpan Timeout { get; set; } = TimeSpan.FromSeconds(15);

    /// <summary>Tiempo máximo para leer una foto: subir la imagen y leer letra a mano tarda más.</summary>
    public TimeSpan PhotoTimeout { get; set; } = TimeSpan.FromSeconds(30);
}
