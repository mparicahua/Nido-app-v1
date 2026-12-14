using System.Net.Http.Headers;
using System.Security.Cryptography;
using System.Text;
using Microsoft.Extensions.Options;

namespace Nido.Api;

/// <summary>
/// Reenvía <c>POST /v1beta/models/{modelo}:generateContent</c> a Gemini. La ruta y la cabecera son
/// las mismas que usa la app con Google, así que para pasar por aquí basta cambiar la dirección y
/// poner el token de Nido donde iba la clave.
/// </summary>
internal static class GeminiProxy
{
    public const string ClientName = "gemini";

    public const string RateLimitPolicy = "gemini";

    /// <summary>Cabecera de la clave en Gemini; aquí lleva el token de Nido.</summary>
    public const string KeyHeader = "x-goog-api-key";

    /// <summary>Una foto de una nota en base64 cabe de sobra.</summary>
    public const long MaxBodyBytes = 12 * 1024 * 1024;

    private const string Action = ":generateContent";

    public static async Task<IResult> ForwardAsync(
        HttpContext context,
        string target,
        IHttpClientFactory clients,
        IOptions<NidoApiOptions> options,
        ILoggerFactory loggers)
    {
        var settings = options.Value;
        var logger = loggers.CreateLogger(typeof(GeminiProxy).FullName!);

        if (!settings.IsConfigured)
        {
            return Error(StatusCodes.Status503ServiceUnavailable, "UNAVAILABLE", "El servidor de Nido no tiene configurada la clave de Gemini.");
        }

        if (!IsAuthorized(context.Request.Headers[KeyHeader].ToString(), settings.AccessToken))
        {
            return Error(StatusCodes.Status401Unauthorized, "UNAUTHENTICATED", "Falta el token de Nido o no es válido.");
        }

        if (!target.EndsWith(Action, StringComparison.Ordinal))
        {
            return Error(StatusCodes.Status404NotFound, "NOT_FOUND", "Solo se reenvía generateContent.");
        }

        var model = target[..^Action.Length];
        if (!settings.IsModelAllowed(model))
        {
            return Error(StatusCodes.Status400BadRequest, "INVALID_ARGUMENT", $"El modelo {model} no está permitido.");
        }

        using var content = new StreamContent(context.Request.Body);
        content.Headers.ContentType = new MediaTypeHeaderValue("application/json");
        using var request = new HttpRequestMessage(HttpMethod.Post, new Uri(settings.GeminiEndpoint, $"models/{Uri.EscapeDataString(model)}{Action}"))
        {
            Content = content,
        };
        request.Headers.Add(KeyHeader, settings.GeminiApiKey);
        request.Headers.Accept.Add(new MediaTypeWithQualityHeaderValue("application/json"));

        try
        {
            using var response = await clients.CreateClient(ClientName).SendAsync(request, context.RequestAborted);
            var body = await response.Content.ReadAsStringAsync(context.RequestAborted);
            var status = (int)response.StatusCode;

            if (status is StatusCodes.Status401Unauthorized or StatusCodes.Status403Forbidden
                || (status == StatusCodes.Status400BadRequest && body.Contains("API_KEY_INVALID", StringComparison.Ordinal)))
            {
                // La clave mala es la del servidor: a la app no le sirve oír que "su clave" falló.
                logger.LogError("Gemini rechazó la clave del servidor ({StatusCode}).", status);
                return Error(StatusCodes.Status502BadGateway, "BAD_GATEWAY", "Gemini rechazó la clave del servidor de Nido.");
            }

            return Results.Content(body, "application/json", Encoding.UTF8, status);
        }
        catch (HttpRequestException ex)
        {
            logger.LogWarning("No se pudo contactar a Gemini: {Message}", ex.Message);
            return Error(StatusCodes.Status502BadGateway, "BAD_GATEWAY", "No pude contactar a Gemini.");
        }
        catch (TaskCanceledException) when (!context.RequestAborted.IsCancellationRequested)
        {
            logger.LogWarning("Gemini no respondió a tiempo.");
            return Error(StatusCodes.Status504GatewayTimeout, "DEADLINE_EXCEEDED", "Gemini no respondió a tiempo.");
        }
    }

    /// <summary>Compara el token en tiempo constante (comparando sus hashes).</summary>
    public static bool IsAuthorized(string? given, string expected)
    {
        if (string.IsNullOrEmpty(given) || string.IsNullOrEmpty(expected))
        {
            return false;
        }

        return CryptographicOperations.FixedTimeEquals(
            SHA256.HashData(Encoding.UTF8.GetBytes(given)),
            SHA256.HashData(Encoding.UTF8.GetBytes(expected)));
    }

    /// <summary>Error con la misma forma que los de Gemini, así la app lo lee igual.</summary>
    private static IResult Error(int status, string code, string message) =>
        Results.Json(new { error = new { code = status, message, status = code } }, statusCode: status);
}
