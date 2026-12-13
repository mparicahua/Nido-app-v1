using Nido.Core.Abstractions;
using Nido.Core.Common;
using Nido.Core.Entities;

namespace Nido.Core.UseCases.History;

public enum LastCompletionStatus
{
    /// <summary>No hay ningún registro que coincida.</summary>
    NeverDone = 0,

    /// <summary>Lo último que pasó fue que se marcó como hecho.</summary>
    Done = 1,

    /// <summary>Se hizo alguna vez, pero después se reabrió (p. ej. "se volvió a acabar").</summary>
    ReopenedSince = 2,
}

/// <summary>Respuesta estructurada a "¿ya compré aceite?".</summary>
/// <param name="Term">Término buscado, normalizado.</param>
/// <param name="LastCompleted">Último evento de tipo "hecho" que coincide, si existe.</param>
/// <param name="LastReopened">Reapertura posterior a <paramref name="LastCompleted"/>, si existe.</param>
public sealed record LastCompletionAnswer(
    string Term,
    LastCompletionStatus Status,
    CompletionEvent? LastCompleted,
    CompletionEvent? LastReopened);

/// <summary>
/// Responde preguntas sobre el historial: "¿ya compré aceite?", "¿cuándo pagué la luz?".
/// </summary>
public sealed class AskLastCompletionUseCase(ICompletionHistoryRepository history)
{
    private const int SearchLimit = 50;

    /// <param name="question">Pregunta en lenguaje natural o directamente el término ("aceite").</param>
    public async Task<LastCompletionAnswer> ExecuteAsync(string question, CancellationToken cancellationToken = default)
    {
        var term = QuestionTermExtractor.Extract(question);
        if (term.Length == 0)
        {
            return new LastCompletionAnswer(term, LastCompletionStatus.NeverDone, null, null);
        }

        var events = await history.FindByTitleAsync(term, SearchLimit, cancellationToken);
        var lastCompleted = events
            .Where(e => e.Kind == CompletionEventKind.Completed)
            .MaxBy(e => e.OccurredAt);

        if (lastCompleted is null)
        {
            return new LastCompletionAnswer(term, LastCompletionStatus.NeverDone, null, null);
        }

        var reopenedAfter = events
            .Where(e => e.Kind == CompletionEventKind.Reopened
                        && e.TaskId == lastCompleted.TaskId
                        && e.OccurredAt > lastCompleted.OccurredAt)
            .MaxBy(e => e.OccurredAt);

        var status = reopenedAfter is null ? LastCompletionStatus.Done : LastCompletionStatus.ReopenedSince;
        return new LastCompletionAnswer(term, status, lastCompleted, reopenedAfter);
    }
}
