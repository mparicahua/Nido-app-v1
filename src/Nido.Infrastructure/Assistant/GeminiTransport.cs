using System.Net;
using System.Net.Http.Headers;
using System.Text;
using System.Text.Json.Nodes;
using Microsoft.Extensions.Logging;
using Nido.Core.Abstractions;

namespace Nido.Infrastructure.Assistant;

/// <summary>
/// Envía una petición <c>generateContent</c> a Gemini y lee la respuesta estructurada. Lo comparten
/// el intérprete de frases y el lector de fotos.
/// </summary>
/// <remarks>
/// La clave viaja en la cabecera <c>x-goog-api-key</c>, nunca en la URL, y no se escribe en los registros.
/// Nunca lanza por fallos del servicio: devuelve un estado. Solo lanza si quien llama cancela.
/// </remarks>
internal sealed class GeminiTransport(HttpClient http, IApiKeyStore keyStore, GeminiOptions options, ILogger logger)
{
    private const string ApiKeyHeader = "x-goog-api-key";

    /// <summary>El modelo rechazó el ajuste de razonamiento una vez: ya no se envía.</summary>
    private volatile bool _thinkingConfigRejected;

    /// <param name="buildRequest">
    /// Arma el cuerpo de la petición (solo se llama si hay clave). Recibe si debe pedir razonamiento mínimo.
    /// </param>
    /// <param name="timeout">Tiempo máximo de espera de esta petición.</param>
    public async Task<InterpretationResult> GenerateAsync(Func<bool, JsonObject> buildRequest, TimeSpan timeout, CancellationToken cancellationToken)
    {
        var apiKey = (await keyStore.GetAsync(cancellationToken))?.Value;
        if (string.IsNullOrWhiteSpace(apiKey))
        {
            return InterpretationResult.NotConfigured;
        }

        using var limit = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        limit.CancelAfter(timeout);

        try
        {
            var limitThinking = !_thinkingConfigRejected;
            var (status, body) = await SendAsync(buildRequest(limitThinking), apiKey, limit.Token);
            if (limitThinking && GeminiProtocol.IsThinkingConfigRejected(status, body))
            {
                // El modelo configurado no admite el ajuste de razonamiento: se recuerda y se repite sin él.
                logger.LogInformation("El modelo de Gemini no acepta el ajuste de razonamiento; se envía sin él.");
                _thinkingConfigRejected = true;
                (status, body) = await SendAsync(buildRequest(false), apiKey, limit.Token);
            }

            if (status is < 200 or > 299)
            {
                if (GeminiProtocol.IsKeyRejected(status, body))
                {
                    logger.LogWarning("Gemini rechazó la clave ({StatusCode}).", status);
                    return InterpretationResult.InvalidKey;
                }

                var error = GeminiProtocol.ErrorMessage(body);
                logger.LogWarning("Gemini respondió {StatusCode}: {Error}", status, error);
                return InterpretationResult.Failed($"Gemini respondió {status}: {error}");
            }

            var interpretation = GeminiProtocol.ParseResponse(body);
            if (interpretation is null)
            {
                logger.LogWarning("La respuesta de Gemini no tenía el formato esperado.");
                return InterpretationResult.Failed($"la respuesta de Gemini no tenía el formato esperado ({GeminiProtocol.FinishReason(body)})");
            }

            return InterpretationResult.Interpreted(interpretation);
        }
        catch (Exception ex) when (cancellationToken.IsCancellationRequested && ex is not OperationCanceledException)
        {
            // En Android, cancelar una petición cierra el socket y llega como WebException("Socket closed"),
            // no como cancelación. Quien canceló (el usuario) espera una cancelación.
            throw new OperationCanceledException("Se canceló la consulta a Gemini.", ex, cancellationToken);
        }
        catch (Exception ex) when (!cancellationToken.IsCancellationRequested && limit.IsCancellationRequested)
        {
            // Se acabó el tiempo. En Android también llega como WebException("Socket closed").
            logger.LogWarning("Gemini no respondió en {Timeout} ({Error}).", timeout, ex.GetType().Name);
            return InterpretationResult.Failed($"Gemini no respondió en {timeout.TotalSeconds:0} s");
        }
        catch (Exception ex) when (ex is HttpRequestException or WebException or IOException)
        {
            // Sin conexión, DNS o conexión cortada: no es un error de la app, solo se pierde la IA en este turno.
            logger.LogWarning("No se pudo contactar a Gemini: {Message}", ex.Message);
            return InterpretationResult.Failed($"sin conexión con Gemini ({ex.GetType().Name}: {ex.Message})");
        }
    }

    private async Task<(int Status, string Body)> SendAsync(JsonObject payload, string apiKey, CancellationToken cancellationToken)
    {
        var uri = new Uri(options.Endpoint, $"models/{Uri.EscapeDataString(options.Model)}:generateContent");
        using var request = new HttpRequestMessage(HttpMethod.Post, uri);
        request.Headers.Add(ApiKeyHeader, apiKey);
        request.Headers.Accept.Add(new MediaTypeWithQualityHeaderValue("application/json"));
        request.Content = new StringContent(payload.ToJsonString(), Encoding.UTF8, "application/json");

        using var response = await http.SendAsync(request, cancellationToken);
        var body = await response.Content.ReadAsStringAsync(cancellationToken);
        return ((int)response.StatusCode, body);
    }
}
