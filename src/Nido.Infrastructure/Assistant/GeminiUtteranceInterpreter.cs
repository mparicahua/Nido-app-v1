using System.Net.Http.Headers;
using System.Text;
using Microsoft.Extensions.Logging;
using Nido.Core.Abstractions;

namespace Nido.Infrastructure.Assistant;

/// <summary>
/// Interpreta frases con Gemini (salida estructurada JSON). Si no hay clave, no hay red o la
/// respuesta no sirve, devuelve un estado y el asistente sigue con las reglas locales.
/// </summary>
/// <remarks>
/// La clave viaja en la cabecera <c>x-goog-api-key</c>, nunca en la URL, y no se escribe en los registros.
/// </remarks>
internal sealed class GeminiUtteranceInterpreter(
    HttpClient http,
    IApiKeyStore keyStore,
    GeminiOptions options,
    ILogger<GeminiUtteranceInterpreter> logger) : IUtteranceInterpreter
{
    private const string ApiKeyHeader = "x-goog-api-key";

    public async Task<InterpretationResult> InterpretAsync(string utterance, InterpretationContext context, CancellationToken cancellationToken = default)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(utterance);
        ArgumentNullException.ThrowIfNull(context);

        var apiKey = (await keyStore.GetAsync(cancellationToken))?.Value;
        if (string.IsNullOrWhiteSpace(apiKey))
        {
            return InterpretationResult.NotConfigured;
        }

        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        timeout.CancelAfter(options.Timeout);

        try
        {
            var uri = new Uri(options.Endpoint, $"models/{Uri.EscapeDataString(options.Model)}:generateContent");
            using var request = new HttpRequestMessage(HttpMethod.Post, uri);
            request.Headers.Add(ApiKeyHeader, apiKey);
            request.Headers.Accept.Add(new MediaTypeWithQualityHeaderValue("application/json"));
            request.Content = new StringContent(
                GeminiProtocol.BuildRequest(utterance, context).ToJsonString(),
                Encoding.UTF8,
                "application/json");

            using var response = await http.SendAsync(request, timeout.Token);
            var body = await response.Content.ReadAsStringAsync(timeout.Token);

            if (!response.IsSuccessStatusCode)
            {
                if (GeminiProtocol.IsKeyRejected((int)response.StatusCode, body))
                {
                    logger.LogWarning("Gemini rechazó la clave ({StatusCode}).", (int)response.StatusCode);
                    return InterpretationResult.InvalidKey;
                }

                logger.LogWarning("Gemini respondió {StatusCode}; se usan las reglas locales.", (int)response.StatusCode);
                return InterpretationResult.Unavailable;
            }

            var interpretation = GeminiProtocol.ParseResponse(body);
            if (interpretation is null)
            {
                logger.LogWarning("La respuesta de Gemini no tenía el formato esperado.");
                return InterpretationResult.Unavailable;
            }

            return InterpretationResult.Interpreted(interpretation);
        }
        catch (OperationCanceledException) when (!cancellationToken.IsCancellationRequested)
        {
            logger.LogWarning("Gemini no respondió en {Timeout}.", options.Timeout);
            return InterpretationResult.Unavailable;
        }
        catch (HttpRequestException ex)
        {
            // Sin conexión o DNS: no es un error de la app, solo se pierde la IA en este turno.
            logger.LogWarning("No se pudo contactar a Gemini: {Message}", ex.Message);
            return InterpretationResult.Unavailable;
        }
    }
}
