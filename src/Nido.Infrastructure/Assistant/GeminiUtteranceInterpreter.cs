using System.Net;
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

    /// <summary>El modelo rechazó el ajuste de razonamiento una vez: ya no se envía.</summary>
    private volatile bool _thinkingConfigRejected;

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
            var (status, body) = await SendAsync(utterance, context, apiKey, limitThinking: !_thinkingConfigRejected, timeout.Token);
            if (!_thinkingConfigRejected && GeminiProtocol.IsThinkingConfigRejected(status, body))
            {
                // El modelo configurado no admite el ajuste de razonamiento: se recuerda y se repite sin él.
                logger.LogInformation("El modelo de Gemini no acepta el ajuste de razonamiento; se envía sin él.");
                _thinkingConfigRejected = true;
                (status, body) = await SendAsync(utterance, context, apiKey, limitThinking: false, timeout.Token);
            }

            if (status is < 200 or > 299)
            {
                if (GeminiProtocol.IsKeyRejected(status, body))
                {
                    logger.LogWarning("Gemini rechazó la clave ({StatusCode}).", status);
                    return InterpretationResult.InvalidKey;
                }

                logger.LogWarning("Gemini respondió {StatusCode}; se usan las reglas locales.", status);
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
        catch (Exception ex) when (cancellationToken.IsCancellationRequested && ex is not OperationCanceledException)
        {
            // En Android, cancelar una petición cierra el socket y llega como WebException("Socket closed"),
            // no como cancelación. Quien canceló (el usuario) espera una cancelación.
            throw new OperationCanceledException("Se canceló la consulta a Gemini.", ex, cancellationToken);
        }
        catch (Exception ex) when (!cancellationToken.IsCancellationRequested && timeout.IsCancellationRequested)
        {
            // Se acabó el tiempo. En Android también llega como WebException("Socket closed").
            logger.LogWarning("Gemini no respondió en {Timeout} ({Error}).", options.Timeout, ex.GetType().Name);
            return InterpretationResult.Unavailable;
        }
        catch (Exception ex) when (ex is HttpRequestException or WebException or IOException)
        {
            // Sin conexión, DNS o conexión cortada: no es un error de la app, solo se pierde la IA en este turno.
            logger.LogWarning("No se pudo contactar a Gemini: {Message}", ex.Message);
            return InterpretationResult.Unavailable;
        }
    }

    private async Task<(int Status, string Body)> SendAsync(
        string utterance,
        InterpretationContext context,
        string apiKey,
        bool limitThinking,
        CancellationToken cancellationToken)
    {
        var uri = new Uri(options.Endpoint, $"models/{Uri.EscapeDataString(options.Model)}:generateContent");
        using var request = new HttpRequestMessage(HttpMethod.Post, uri);
        request.Headers.Add(ApiKeyHeader, apiKey);
        request.Headers.Accept.Add(new MediaTypeWithQualityHeaderValue("application/json"));
        request.Content = new StringContent(
            GeminiProtocol.BuildRequest(utterance, context, limitThinking).ToJsonString(),
            Encoding.UTF8,
            "application/json");

        using var response = await http.SendAsync(request, cancellationToken);
        var body = await response.Content.ReadAsStringAsync(cancellationToken);
        return ((int)response.StatusCode, body);
    }
    }
}
