using Microsoft.Extensions.Logging;
using Nido.Core.Abstractions;

namespace Nido.Infrastructure.Assistant;

/// <summary>
/// Interpreta frases con Gemini (salida estructurada JSON). Si no hay clave, no hay red o la
/// respuesta no sirve, devuelve un estado y el asistente sigue con las reglas locales.
/// </summary>
internal sealed class GeminiUtteranceInterpreter(
    HttpClient http,
    IApiKeyStore keyStore,
    GeminiOptions options,
    ILogger<GeminiUtteranceInterpreter> logger) : IUtteranceInterpreter
{
    private readonly GeminiTransport _transport = new(http, keyStore, options, logger);
    private readonly TimeSpan _timeout = options.Timeout;

    public Task<InterpretationResult> InterpretAsync(string utterance, InterpretationContext context, CancellationToken cancellationToken = default)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(utterance);
        ArgumentNullException.ThrowIfNull(context);

        return _transport.GenerateAsync(
            limitThinking => GeminiProtocol.BuildRequest(utterance, context, limitThinking),
            _timeout,
            cancellationToken);
    }
}
