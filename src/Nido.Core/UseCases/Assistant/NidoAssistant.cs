using System.Globalization;
using Nido.Core.Abstractions;
using Nido.Core.Common;
using Nido.Core.Entities;
using Nido.Core.UseCases.History;
using Nido.Core.UseCases.Memories;

namespace Nido.Core.UseCases.Assistant;

/// <summary>
/// El asistente de Nido: entiende la frase (Gemini o reglas locales) y la resuelve con los casos de uso.
/// </summary>
/// <remarks>
/// <list type="bullet">
/// <item>Preguntas y recuerdos se responden al momento; los recuerdos se guardan al momento.</item>
/// <item>Tareas nuevas y cosas hechas no se guardan aquí: se devuelven como <see cref="TaskProposal"/>
/// para que el usuario las confirme ("Entendí 3 tareas") y se aplican con <see cref="ApplyTaskProposalUseCase"/>.</item>
/// </list>
/// Si <see cref="IUtteranceInterpreter"/> no responde (sin clave, sin red), se usa <see cref="RuleBasedInterpreter"/>.
/// </remarks>
public sealed class NidoAssistant(
    IUtteranceInterpreter interpreter,
    ITaskRepository tasks,
    ITaskListRepository lists,
    AskLastCompletionUseCase askLastCompletion,
    SaveMemoryUseCase saveMemory,
    SearchMemoriesUseCase searchMemories,
    ConversationMemory conversation,
    TimeProvider timeProvider) : IAssistant
{
    public const string HelpReply =
        "Todavía no entiendo eso. Puedo agregar tareas («agrega pan y leche a compras»), " +
        "registrar lo que hiciste («ya compré aceite»), responder «¿ya pagué la luz?», " +
        "guardar algo con «recuerda que…» y buscarlo con «¿dónde…?».";

    public const string InvalidKeyNote = "(Tu clave de Gemini no funcionó y usé las reglas locales: revísala en Ajustes).";

    /// <summary>Hora para tareas con fecha pero sin hora ("mañana").</summary>
    public static readonly TimeOnly DefaultDueTime = new(9, 0);

    private const int PendingSearchLimit = 10;
    private const int MaxTitlesInReply = 5;

    private static readonly CultureInfo Spanish = CultureInfo.GetCultureInfo("es");

    public async Task<AssistantReply> ReplyAsync(string message, EntitySource source = EntitySource.Assistant, CancellationToken cancellationToken = default)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(message);

        var allLists = await lists.GetAllAsync(cancellationToken);
        var context = new InterpretationContext(
            timeProvider.GetUtcNow(),
            timeProvider.LocalTimeZone,
            [.. allLists.Select(l => l.Name)],
            conversation.Recent());

        var result = await interpreter.InterpretAsync(message, context, cancellationToken);
        var usedModel = result is { Status: InterpretationStatus.Interpreted, Interpretation: not null };
        var interpretation = usedModel ? result.Interpretation! : RuleBasedInterpreter.Interpret(message, context);

        var reply = interpretation.Intent switch
        {
            AssistantIntent.AskHistory => await AnswerHistoryAsync(interpretation.Query ?? message, cancellationToken),
            AssistantIntent.SaveMemory => await SaveMemoryAsync(interpretation.Memory, source, cancellationToken),
            AssistantIntent.RecallMemory => await RecallAsync(interpretation.Query ?? message, cancellationToken),
            AssistantIntent.CreateTasks => ProposeNewTasks(interpretation.Tasks, allLists, context, source),
            AssistantIntent.LogDone => await ProposeDoneAsync(interpretation.Tasks, allLists, source, cancellationToken),
            _ => null,
        } ?? new AssistantReply(HelpReply, AssistantIntent.Unknown);

        if (result.Status == InterpretationStatus.InvalidKey)
        {
            reply = reply with { Text = $"{reply.Text} {InvalidKeyNote}" };
        }

        conversation.Add(message.Trim(), reply.Text);
        return reply with { UsedLanguageModel = usedModel };
    }

    private async Task<AssistantReply> AnswerHistoryAsync(string question, CancellationToken cancellationToken)
    {
        var answer = await askLastCompletion.ExecuteAsync(question, cancellationToken);

        var text = answer.Status switch
        {
            LastCompletionStatus.Done =>
                $"Sí. Marcaste «{answer.LastCompleted!.TitleSnapshot}» como hecho {DescribeWithDate(answer.LastCompleted.OccurredAt)}.",
            LastCompletionStatus.ReopenedSince =>
                $"Lo hiciste {DescribeWithDate(answer.LastCompleted!.OccurredAt)}, pero lo volviste a marcar como pendiente " +
                $"{Describe(answer.LastReopened!.OccurredAt)}.",
            _ when answer.Term.Length == 0 => "¿Sobre qué quieres que busque en tu historial?",
            _ => $"No encuentro «{answer.Term}» en tu historial.",
        };

        return new AssistantReply(text, AssistantIntent.AskHistory);
    }

    private async Task<AssistantReply?> SaveMemoryAsync(string? content, EntitySource source, CancellationToken cancellationToken)
    {
        if (string.IsNullOrWhiteSpace(content))
        {
            return null;
        }

        var note = await saveMemory.ExecuteAsync(RuleBasedInterpreter.Capitalize(content.Trim()), source, cancellationToken);
        return new AssistantReply($"Anotado: «{note.Content}».", AssistantIntent.SaveMemory);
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

    private static AssistantReply? ProposeNewTasks(
        IReadOnlyList<InterpretedTask> interpreted,
        IReadOnlyList<TaskList> allLists,
        InterpretationContext context,
        EntitySource source)
    {
        var items = interpreted
            .Where(t => !string.IsNullOrWhiteSpace(t.Title))
            .Select(t =>
            {
                var list = ResolveList(t.ListName, allLists);
                return new ProposedTask(
                    ProposedTaskKind.Create,
                    Title(t.Title),
                    ListId: list?.Id,
                    ListName: list?.Name,
                    DueAt: ToDueAt(t, context));
            })
            .ToList();

        if (items.Count == 0)
        {
            return null;
        }

        var text = items.Count == 1
            ? $"Entendí una tarea: «{items[0].Title}». ¿La guardo?"
            : $"Entendí {items.Count} tareas{TitlesSuffix(items)}. Revísalas antes de guardar.";

        return new AssistantReply(text, AssistantIntent.CreateTasks, new TaskProposal(AssistantIntent.CreateTasks, items, source));
    }

    private async Task<AssistantReply?> ProposeDoneAsync(
        IReadOnlyList<InterpretedTask> interpreted,
        IReadOnlyList<TaskList> allLists,
        EntitySource source,
        CancellationToken cancellationToken)
    {
        var items = new List<ProposedTask>();
        var firstTerm = string.Empty;
        foreach (var done in interpreted.Where(t => !string.IsNullOrWhiteSpace(t.Title)))
        {
            var term = TextNormalizer.Normalize(done.Title);
            if (firstTerm.Length == 0)
            {
                firstTerm = term;
            }

            var pending = await tasks.FindPendingByTitleAsync(term, PendingSearchLimit, cancellationToken);

            // La coincidencia exacta gana; si no, la más corta ("aceite" → "Aceite de oliva" antes que "Aceite de oliva extra").
            var match = pending.FirstOrDefault(t => t.NormalizedTitle == term) ?? pending.MinBy(t => t.Title.Length);
            if (match is not null && items.TrueForAll(i => i.TaskId != match.Id))
            {
                var list = allLists.FirstOrDefault(l => l.Id == match.ListId);
                items.Add(new ProposedTask(ProposedTaskKind.CompleteExisting, match.Title, match.Id, match.ListId, list?.Name));
            }
            else if (match is null)
            {
                items.Add(new ProposedTask(ProposedTaskKind.LogDoneNew, Title(done.Title)));
            }
        }

        if (items.Count == 0)
        {
            return null;
        }

        string text;
        if (items.Count == 1)
        {
            var item = items[0];
            text = item.Kind == ProposedTaskKind.CompleteExisting
                ? $"¿Marco «{item.Title}» como hecho hoy?"
                : $"No tenías «{item.Title}» pendiente. ¿Lo registro como hecho hoy?";

            // Por si en realidad era una pregunta ("¿ya compré aceite?" dicho sin entonación clara).
            var previous = await askLastCompletion.ExecuteAsync(firstTerm, cancellationToken);
            if (previous.LastCompleted is { } last)
            {
                text += $" La última vez fue {Describe(last.OccurredAt)}.";
            }
        }
        else
        {
            text = $"Entendí {items.Count} cosas hechas{TitlesSuffix(items)}. ¿Las marco como hechas hoy?";
        }

        return new AssistantReply(text, AssistantIntent.LogDone, new TaskProposal(AssistantIntent.LogDone, items, source));
    }

    private static TaskList? ResolveList(string? name, IReadOnlyList<TaskList> allLists)
    {
        var wanted = TextNormalizer.Normalize(name);
        if (wanted.Length == 0)
        {
            return null;
        }

        return allLists.FirstOrDefault(l => TextNormalizer.Normalize(l.Name) == wanted)
               ?? allLists.FirstOrDefault(l =>
               {
                   var listName = TextNormalizer.Normalize(l.Name);
                   return listName.Contains(wanted, StringComparison.Ordinal) || wanted.Contains(listName, StringComparison.Ordinal);
               });
    }

    private static DateTimeOffset? ToDueAt(InterpretedTask task, InterpretationContext context)
    {
        if (task.DueDate is null && task.DueTime is null)
        {
            return null;
        }

        var date = task.DueDate ?? context.Today;
        var local = date.ToDateTime(task.DueTime ?? DefaultDueTime, DateTimeKind.Unspecified);
        return new DateTimeOffset(local, context.TimeZone.GetUtcOffset(local));
    }

    private static string Title(string text)
    {
        var title = RuleBasedInterpreter.Capitalize(text.Trim());
        return title.Length <= TaskItem.MaxTitleLength ? title : title[..TaskItem.MaxTitleLength].TrimEnd();
    }

    /// <summary>": pan, leche y huevos" (o nada si son demasiadas para leerlas en voz alta).</summary>
    private static string TitlesSuffix(List<ProposedTask> items)
    {
        if (items.Count > MaxTitlesInReply)
        {
            return string.Empty;
        }

        var titles = items.Select(i => i.Title.ToLower(Spanish)).ToList();
        return $": {string.Join(", ", titles[..^1])} y {titles[^1]}";
    }

    private string Describe(DateTimeOffset moment) =>
        RelativeTime.Describe(moment, timeProvider.GetUtcNow(), timeProvider.LocalTimeZone);

    private string DescribeWithDate(DateTimeOffset moment)
    {
        var local = TimeZoneInfo.ConvertTime(moment, timeProvider.LocalTimeZone);
        return $"{Describe(moment)} ({local.ToString("dddd d 'de' MMMM", Spanish)})";
    }
}
