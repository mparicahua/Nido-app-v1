using System.Globalization;
using Nido.Core.Abstractions;
using Nido.Core.Common;
using Nido.Core.Entities;
using Nido.Core.UseCases.History;
using Nido.Core.UseCases.Memories;

namespace Nido.Core.UseCases.Assistant;

/// <summary>
/// Asistente sin IA para la fase 0: reconoce un puñado de frases con reglas simples.
/// </summary>
public sealed class RuleBasedAssistant(
    AskLastCompletionUseCase askLastCompletion,
    SaveMemoryUseCase saveMemory,
    SearchMemoriesUseCase searchMemories,
    TimeProvider timeProvider) : IAssistant
{
    private static readonly CultureInfo Spanish = CultureInfo.GetCultureInfo("es");

    private static readonly string[] SaveMemoryPrefixes = ["recuerda que ", "anota que ", "recuerda ", "anota ", "guarda que "];

    private static readonly string[] RecallWords = ["donde", "cual"];

    private static readonly string[] HistoryWords = ["ya", "cuando"];

    public async Task<AssistantReply> ReplyAsync(string message, EntitySource source = EntitySource.Assistant, CancellationToken cancellationToken = default)
    {
        var normalized = TextNormalizer.Normalize(message).TrimStart('¿', '¡');

        if (TryStripPrefix(message, normalized, out var memory))
        {
            var note = await saveMemory.ExecuteAsync(memory, source, cancellationToken);
            return new AssistantReply($"Anotado: «{note.Content}».", AssistantIntent.SaveMemory);
        }

        var words = new string(normalized.Select(c => char.IsLetterOrDigit(c) ? c : ' ').ToArray())
            .Split(' ', StringSplitOptions.RemoveEmptyEntries);

        if (words.Any(RecallWords.Contains))
        {
            return await RecallAsync(message, cancellationToken);
        }

        if (words.Any(HistoryWords.Contains) || normalized.Contains("ultima vez", StringComparison.Ordinal))
        {
            return await AnswerHistoryAsync(message, cancellationToken);
        }

        return new AssistantReply(
            "Todavía no entiendo eso. Por ahora puedo responder «¿ya compré aceite?», " +
            "guardar algo con «recuerda que…» y buscarlo con «¿dónde…?».",
            AssistantIntent.Unknown);
    }

    private async Task<AssistantReply> AnswerHistoryAsync(string question, CancellationToken cancellationToken)
    {
        var answer = await askLastCompletion.ExecuteAsync(question, cancellationToken);
        var now = timeProvider.GetUtcNow();
        var zone = timeProvider.LocalTimeZone;

        var text = answer.Status switch
        {
            LastCompletionStatus.Done =>
                $"Sí. Marcaste «{answer.LastCompleted!.TitleSnapshot}» como hecho {Describe(answer.LastCompleted.OccurredAt)}.",
            LastCompletionStatus.ReopenedSince =>
                $"Lo hiciste {Describe(answer.LastCompleted!.OccurredAt)}, pero lo volviste a marcar como pendiente " +
                $"{RelativeTime.Describe(answer.LastReopened!.OccurredAt, now, zone)}.",
            _ when answer.Term.Length == 0 => "¿Sobre qué quieres que busque en tu historial?",
            _ => $"No encuentro «{answer.Term}» en tu historial.",
        };

        return new AssistantReply(text, AssistantIntent.AskHistory);

        string Describe(DateTimeOffset moment)
        {
            var relative = RelativeTime.Describe(moment, now, zone);
            var local = TimeZoneInfo.ConvertTime(moment, zone);
            return $"{relative} ({local.ToString("dddd d 'de' MMMM", Spanish)})";
        }
    }

    private async Task<AssistantReply> RecallAsync(string question, CancellationToken cancellationToken)
    {
        var words = QuestionTermExtractor.Extract(question).Split(' ', StringSplitOptions.RemoveEmptyEntries);
        if (words.Length == 0)
        {
            return new AssistantReply("¿Qué quieres que busque en tus recuerdos?", AssistantIntent.RecallMemory);
        }

        // La palabra más larga suele ser la más informativa ("llaves", "zapatos", "wifi").
        var key = words.MaxBy(w => w.Length)!;
        var notes = await searchMemories.ExecuteAsync(key, cancellationToken);

        return notes.Count == 0
            ? new AssistantReply($"No tengo nada anotado sobre «{key}».", AssistantIntent.RecallMemory)
            : new AssistantReply($"Me dijiste: «{notes[0].Content}»", AssistantIntent.RecallMemory);
    }

    private static bool TryStripPrefix(string original, string normalized, out string remainder)
    {
        var offset = original.Length - original.TrimStart().Length;
        foreach (var prefix in SaveMemoryPrefixes)
        {
            if (normalized.StartsWith(prefix, StringComparison.Ordinal) && original.Length > offset + prefix.Length)
            {
                var rest = original[(offset + prefix.Length)..].Trim();
                if (rest.Length > 0)
                {
                    remainder = char.ToUpper(rest[0], Spanish) + rest[1..];
                    return true;
                }
            }
        }

        remainder = string.Empty;
        return false;
    }
}
