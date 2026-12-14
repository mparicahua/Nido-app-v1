using Microsoft.Extensions.Logging;
using Nido.Core.Abstractions;

namespace Nido.Infrastructure.Assistant;

/// <summary>
/// Lee las tareas escritas en una foto con Gemini (entrada de imagen y salida estructurada JSON).
/// </summary>
/// <remarks>La foto se envía solo cuando el usuario toma o elige una en la pantalla Capturar.</remarks>
internal sealed class GeminiNoteReader(
    HttpClient http,
    IApiKeyStore keyStore,
    GeminiOptions options,
    ILogger<GeminiNoteReader> logger) : INoteReader
{
    private readonly GeminiTransport _transport = new(http, keyStore, options, logger);
    private readonly TimeSpan _timeout = options.PhotoTimeout;
    private readonly ILogger _logger = logger;

    public async Task<NoteReadResult> ReadAsync(NoteImage image, InterpretationContext context, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(image);
        ArgumentNullException.ThrowIfNull(context);

        if (image.Content.Length == 0 || image.Content.Length > NoteImage.MaxBytes)
        {
            _logger.LogWarning("La foto pesa {Bytes} bytes: no se envía.", image.Content.Length);
            return new NoteReadResult(InterpretationStatus.Unavailable, [], $"la foto pesa {image.Content.Length / 1024} KB");
        }

        var result = await _transport.GenerateAsync(
            limitThinking => GeminiProtocol.BuildNoteRequest(image, context, limitThinking),
            _timeout,
            cancellationToken);

        return result switch
        {
            { Status: InterpretationStatus.Interpreted, Interpretation: { } interpretation } =>
                new NoteReadResult(InterpretationStatus.Interpreted, interpretation.Intent == AssistantIntent.CreateTasks ? interpretation.Tasks : []),
            { Status: InterpretationStatus.NotConfigured } => NoteReadResult.NotConfigured,
            { Status: InterpretationStatus.InvalidKey } => NoteReadResult.InvalidKey,
            _ => new NoteReadResult(InterpretationStatus.Unavailable, [], result.Detail),
        };
    }
}
