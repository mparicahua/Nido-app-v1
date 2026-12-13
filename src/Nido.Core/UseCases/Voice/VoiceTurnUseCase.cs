using Nido.Core.Abstractions;
using Nido.Core.Entities;

namespace Nido.Core.UseCases.Voice;

/// <summary>Fase de un turno de voz; la interfaz la usa para animar el orbe.</summary>
public enum VoicePhase
{
    Idle = 0,
    Listening = 1,
    Thinking = 2,
    Speaking = 3,
}

/// <summary>Avance de un turno de voz.</summary>
/// <param name="Text">
/// Según la fase: <see cref="VoicePhase.Listening"/> → texto parcial reconocido;
/// <see cref="VoicePhase.Thinking"/> → lo que dijo el usuario; <see cref="VoicePhase.Speaking"/> → la respuesta.
/// </param>
/// <param name="Level">Nivel de la voz del usuario [0, 1] mientras escucha.</param>
public sealed record VoiceTurnUpdate(VoicePhase Phase, string? Text = null, double? Level = null);

public enum VoiceTurnOutcome
{
    Answered = 0,
    NotUnderstood = 1,
    PermissionDenied = 2,
    Unavailable = 3,
    Failed = 4,
}

/// <param name="UserText">Lo que dijo el usuario, si se reconoció.</param>
/// <param name="ReplyText">Lo que Nido responde (o la explicación del problema).</param>
/// <param name="WasSpoken">Si la respuesta se leyó en voz alta.</param>
/// <param name="Proposal">Tareas o cosas hechas que el usuario debe confirmar antes de guardarse.</param>
public sealed record VoiceTurnResult(VoiceTurnOutcome Outcome, string? UserText, string ReplyText, bool WasSpoken, TaskProposal? Proposal = null);

/// <summary>
/// Un turno de conversación por voz: escuchar → entender → responder en voz alta.
/// </summary>
/// <remarks>
/// No depende de la plataforma: el reconocimiento y la síntesis llegan como puertos
/// (<see cref="ISpeechInput"/>, <see cref="ISpeechOutput"/>) y la respuesta sale de <see cref="IAssistant"/>.
/// </remarks>
public sealed class VoiceTurnUseCase(ISpeechInput speechInput, ISpeechOutput speechOutput, IAssistant assistant)
{
    public const string NotUnderstoodReply = "No te entendí bien. ¿Me lo repites?";
    public const string PermissionDeniedReply = "Necesito permiso para usar el micrófono. Puedes darlo en los ajustes de Android.";
    public const string UnavailableReply = "Este teléfono no tiene reconocimiento de voz en español disponible.";
    public const string FailedReply = "No pude escucharte. Inténtalo de nuevo en un momento.";

    /// <summary>Escucha al usuario y responde.</summary>
    /// <param name="speakReply">Si es <c>false</c>, la respuesta solo se devuelve como texto.</param>
    public async Task<VoiceTurnResult> ListenAndReplyAsync(
        IProgress<VoiceTurnUpdate>? progress,
        bool speakReply = true,
        CancellationToken cancellationToken = default)
    {
        try
        {
            if (!speechInput.IsAvailable)
            {
                return Problem(VoiceTurnOutcome.Unavailable, UnavailableReply);
            }

            if (!await speechInput.EnsurePermissionAsync(cancellationToken))
            {
                return Problem(VoiceTurnOutcome.PermissionDenied, PermissionDeniedReply);
            }

            progress?.Report(new VoiceTurnUpdate(VoicePhase.Listening));
            var listening = new CallbackProgress<SpeechProgress>(p =>
                progress?.Report(new VoiceTurnUpdate(VoicePhase.Listening, p.PartialText, p.Level)));
            var heard = await speechInput.ListenAsync(listening, cancellationToken);

            return heard.Outcome switch
            {
                SpeechInputOutcome.Recognized => await AnswerAsync(heard.Text, progress, speakReply, cancellationToken),
                SpeechInputOutcome.NotUnderstood => await SpeakProblemAsync(progress, speakReply, cancellationToken),
                SpeechInputOutcome.PermissionDenied => Problem(VoiceTurnOutcome.PermissionDenied, PermissionDeniedReply),
                SpeechInputOutcome.Unavailable => Problem(VoiceTurnOutcome.Unavailable, UnavailableReply),
                _ => Problem(VoiceTurnOutcome.Failed, FailedReply),
            };
        }
        finally
        {
            progress?.Report(new VoiceTurnUpdate(VoicePhase.Idle));
        }
    }

    /// <summary>Responde a una frase ya conocida (p. ej. una sugerencia tocada) sin escuchar.</summary>
    public async Task<VoiceTurnResult> ReplyAsync(
        string utterance,
        IProgress<VoiceTurnUpdate>? progress,
        bool speakReply = true,
        CancellationToken cancellationToken = default)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(utterance);

        try
        {
            return await AnswerAsync(utterance.Trim(), progress, speakReply, cancellationToken);
        }
        finally
        {
            progress?.Report(new VoiceTurnUpdate(VoicePhase.Idle));
        }
    }

    private async Task<VoiceTurnResult> AnswerAsync(string utterance, IProgress<VoiceTurnUpdate>? progress, bool speakReply, CancellationToken cancellationToken)
    {
        progress?.Report(new VoiceTurnUpdate(VoicePhase.Thinking, utterance));
        var reply = await assistant.ReplyAsync(utterance, EntitySource.Voice, cancellationToken);

        if (speakReply)
        {
            progress?.Report(new VoiceTurnUpdate(VoicePhase.Speaking, reply.Text));
            await speechOutput.SpeakAsync(reply.Text, cancellationToken);
        }

        return new VoiceTurnResult(VoiceTurnOutcome.Answered, utterance, reply.Text, speakReply, reply.Proposal);
    }

    /// <summary>Si no se entendió, se pide repetir también en voz alta: es lo natural en una conversación.</summary>
    private async Task<VoiceTurnResult> SpeakProblemAsync(IProgress<VoiceTurnUpdate>? progress, bool speakReply, CancellationToken cancellationToken)
    {
        if (speakReply)
        {
            progress?.Report(new VoiceTurnUpdate(VoicePhase.Speaking, NotUnderstoodReply));
            await speechOutput.SpeakAsync(NotUnderstoodReply, cancellationToken);
        }

        return new VoiceTurnResult(VoiceTurnOutcome.NotUnderstood, null, NotUnderstoodReply, speakReply);
    }

    private static VoiceTurnResult Problem(VoiceTurnOutcome outcome, string reply) => new(outcome, null, reply, WasSpoken: false);

    /// <summary>
    /// <see cref="IProgress{T}"/> síncrono: reenvía el avance en el mismo hilo, sin pasar por
    /// <c>SynchronizationContext</c> (eso lo decide quien recibe el avance final).
    /// </summary>
    private sealed class CallbackProgress<T>(Action<T> callback) : IProgress<T>
    {
        public void Report(T value) => callback(value);
    }
}
