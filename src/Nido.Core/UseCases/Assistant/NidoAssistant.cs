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
        "contarte qué tienes pendiente («¿qué tengo hoy?»), cambiar o borrar tareas, " +
        "registrar lo que hiciste («ya compré aceite»), responder «¿ya pagué la luz?», " +
        "guardar algo con «recuerda que…» y buscarlo con «¿dónde…?».";

    /// <summary>Lo que el chat ofrece tocar cuando Nido no entendió.</summary>
    public static readonly IReadOnlyList<string> HelpOptions =
        ["¿Qué tengo hoy?", "¿Qué tengo pendiente?", "¿Ya compré aceite?"];

    /// <summary>Cuántas casillas muestra como máximo una consulta de pendientes.</summary>
    public const int MaxChecklistItems = 15;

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
            AssistantIntent.QueryPending => await AnswerPendingAsync(interpretation, allLists, context, cancellationToken),
            AssistantIntent.EditTask => await ProposeEditAsync(interpretation, allLists, context, source, cancellationToken),
            AssistantIntent.DeleteTasks => await ProposeDeleteAsync(interpretation.Tasks, allLists, source, cancellationToken),
            AssistantIntent.Chat => FreeReply(interpretation),
            _ => null,
        } ?? new AssistantReply(HelpReply, AssistantIntent.Unknown, Blocks: [new OptionsBlock(HelpOptions)]);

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

    /// <summary>"¿Qué tengo en compras?", "¿qué tengo hoy?", "¿qué me falta?": texto para leer y casillas para el chat.</summary>
    private async Task<AssistantReply> AnswerPendingAsync(
        UtteranceInterpretation interpretation,
        IReadOnlyList<TaskList> allLists,
        InterpretationContext context,
        CancellationToken cancellationToken)
    {
        string where;
        List<TaskItem> pending;
        var undatedNote = string.Empty;

        if (!string.IsNullOrWhiteSpace(interpretation.ListName))
        {
            if (ResolveList(interpretation.ListName, allLists) is not { } list)
            {
                var names = allLists.Select(l => l.Name).ToList();
                var text = names.Count == 0
                    ? $"No tienes una lista llamada «{interpretation.ListName}». Todavía no creaste listas."
                    : $"No tienes una lista llamada «{interpretation.ListName}». Tus listas son {JoinNames(names)}.";
                var options = names.Take(3).Select(n => $"¿Qué tengo en {n.ToLower(Spanish)}?").ToList();
                return new AssistantReply(text, AssistantIntent.QueryPending, Blocks: options.Count == 0 ? null : [new OptionsBlock(options)]);
            }

            where = $" en {list.Name}";
            pending = [.. (await tasks.GetByListAsync(list.Id, cancellationToken))
                .Where(t => !t.IsDone)
                .OrderBy(t => t.DueAt ?? DateTimeOffset.MaxValue)
                .ThenBy(t => t.CreatedAt)];
        }
        else if (interpretation.Day is { } day)
        {
            var (start, end) = DayBounds(day, context);
            var isToday = day == context.Today;
            where = isToday ? " para hoy" : day == context.Today.AddDays(1) ? " para mañana" : $" para el {day.ToString("dddd d", Spanish)}";

            // Hoy incluye lo atrasado: también hay que hacerlo.
            pending = [.. (await tasks.GetPendingDueBeforeAsync(end, cancellationToken))
                .Where(t => isToday || t.DueAt >= start)
                .OrderBy(t => t.DueAt)];

            if (isToday)
            {
                var undated = await tasks.GetPendingWithoutDueDateAsync(cancellationToken);
                if (undated.Count > 0)
                {
                    undatedNote = undated.Count == 1
                        ? " Además tienes 1 tarea sin fecha."
                        : $" Además tienes {undated.Count} tareas sin fecha.";
                }
            }
        }
        else
        {
            where = string.Empty;
            var dated = await tasks.GetPendingDueBeforeAsync(DateTimeOffset.MaxValue, cancellationToken);
            var undated = await tasks.GetPendingWithoutDueDateAsync(cancellationToken);
            pending = [.. dated.OrderBy(t => t.DueAt), .. undated.OrderBy(t => t.CreatedAt)];
        }

        if (pending.Count == 0)
        {
            return new AssistantReply($"No tienes nada pendiente{where}.{undatedNote}", AssistantIntent.QueryPending);
        }

        var titles = pending.Select(t => t.Title.ToLower(Spanish)).ToList();
        var listed = titles.Count <= MaxTitlesInReply
            ? JoinNames(titles)
            : $"{string.Join(", ", titles[..MaxTitlesInReply])} y {titles.Count - MaxTitlesInReply} más";
        var count = pending.Count == 1 ? "1 pendiente" : $"{pending.Count} pendientes";
        var reply = $"Tienes {count}{where}: {listed}.{undatedNote}";

        var entries = pending
            .Take(MaxChecklistItems)
            .Select(t => new ChecklistEntry(t.Id, t.Title, IsDone: false, EntryDetail(t, allLists, context)))
            .ToList();
        return new AssistantReply(reply, AssistantIntent.QueryPending, Blocks: [new ChecklistBlock(entries)]);
    }

    /// <summary>"Cambia pan por pan integral", "mueve el dentista al viernes": se confirma antes de guardar.</summary>
    private async Task<AssistantReply?> ProposeEditAsync(
        UtteranceInterpretation interpretation,
        IReadOnlyList<TaskList> allLists,
        InterpretationContext context,
        EntitySource source,
        CancellationToken cancellationToken)
    {
        if (string.IsNullOrWhiteSpace(interpretation.Query) || interpretation.Tasks.Count == 0)
        {
            return null;
        }

        var target = await FindPendingAsync(interpretation.Query, null, cancellationToken);
        if (target is null)
        {
            return new AssistantReply($"No encuentro «{interpretation.Query.Trim()}» entre tus pendientes.", AssistantIntent.EditTask);
        }

        var change = interpretation.Tasks[0];
        var changes = new List<string>();

        var title = string.IsNullOrWhiteSpace(change.Title) ? target.Title : Title(change.Title);
        if (!string.Equals(title, target.Title, StringComparison.Ordinal))
        {
            changes.Add($"se llamará «{title}»");
        }

        var listId = target.ListId;
        var listName = allLists.FirstOrDefault(l => l.Id == target.ListId)?.Name;
        if (ResolveList(change.ListName, allLists) is { } newList && newList.Id != target.ListId)
        {
            (listId, listName) = (newList.Id, newList.Name);
            changes.Add($"pasa a {newList.Name}");
        }

        var dueAt = target.DueAt;
        if (change.DueDate is not null || change.DueTime is not null)
        {
            // Solo la hora ("a las 6") conserva el día que ya tenía.
            var keepDay = change.DueDate is null && target.DueAt is { } current
                ? DateOnly.FromDateTime(TimeZoneInfo.ConvertTime(current, context.TimeZone).DateTime)
                : (DateOnly?)null;
            dueAt = ToDueAt(change with { DueDate = change.DueDate ?? keepDay }, context);
            if (dueAt != target.DueAt)
            {
                changes.Add($"queda para {RelativeDay(dueAt!.Value, context)}");
            }
        }

        if (changes.Count == 0)
        {
            return new AssistantReply($"«{target.Title}» ya está así. ¿Qué quieres cambiarle?", AssistantIntent.EditTask);
        }

        var item = new ProposedTask(ProposedTaskKind.Update, title, target.Id, listId, listName, dueAt, target.Title);
        var text = $"¿Cambio «{target.Title}»? {RuleBasedInterpreter.Capitalize(JoinNames(changes))}.";
        return new AssistantReply(text, AssistantIntent.EditTask, new TaskProposal(AssistantIntent.EditTask, [item], source));
    }

    /// <summary>"Borra la leche", "quita pan y huevos de compras": se confirma antes de borrar.</summary>
    private async Task<AssistantReply?> ProposeDeleteAsync(
        IReadOnlyList<InterpretedTask> interpreted,
        IReadOnlyList<TaskList> allLists,
        EntitySource source,
        CancellationToken cancellationToken)
    {
        var items = new List<ProposedTask>();
        var missing = new List<string>();
        foreach (var wanted in interpreted.Where(t => !string.IsNullOrWhiteSpace(t.Title)))
        {
            var list = ResolveList(wanted.ListName, allLists);
            var match = await FindPendingAsync(wanted.Title, list?.Id, cancellationToken);
            if (match is null)
            {
                missing.Add(wanted.Title.Trim().ToLower(Spanish));
            }
            else if (items.TrueForAll(i => i.TaskId != match.Id))
            {
                var listName = allLists.FirstOrDefault(l => l.Id == match.ListId)?.Name;
                items.Add(new ProposedTask(ProposedTaskKind.Delete, match.Title, match.Id, match.ListId, listName, match.DueAt));
            }
        }

        if (items.Count == 0)
        {
            return missing.Count == 0
                ? null
                : new AssistantReply($"No encuentro {QuotedNames(missing)} entre tus pendientes.", AssistantIntent.DeleteTasks);
        }

        var text = items.Count == 1
            ? $"¿Borro «{items[0].Title}»?"
            : $"¿Borro {items.Count} tareas{TitlesSuffix(items)}?";
        if (missing.Count > 0)
        {
            text += $" No encontré {QuotedNames(missing)}.";
        }

        return new AssistantReply(text, AssistantIntent.DeleteTasks, new TaskProposal(AssistantIntent.DeleteTasks, items, source));
    }

    /// <summary>Saludos y preguntas generales: Nido responde con sus palabras (Gemini) y, si aplica, con opciones.</summary>
    private static AssistantReply? FreeReply(UtteranceInterpretation interpretation)
    {
        if (string.IsNullOrWhiteSpace(interpretation.Reply))
        {
            return null;
        }

        var options = interpretation.Options?
            .Where(o => !string.IsNullOrWhiteSpace(o))
            .Select(o => o.Trim())
            .Take(4)
            .ToList();
        return new AssistantReply(
            interpretation.Reply.Trim(),
            AssistantIntent.Chat,
            Blocks: options is { Count: > 0 } ? [new OptionsBlock(options)] : null);
    }

    /// <summary>La tarea pendiente que mejor coincide: exacta primero, si no la de título más corto.</summary>
    private async Task<TaskItem?> FindPendingAsync(string title, Guid? listId, CancellationToken cancellationToken)
    {
        var term = TextNormalizer.Normalize(title);
        if (term.Length == 0)
        {
            return null;
        }

        var pending = (await tasks.FindPendingByTitleAsync(term, PendingSearchLimit, cancellationToken))
            .Where(t => listId is null || t.ListId == listId)
            .ToList();
        return pending.FirstOrDefault(t => t.NormalizedTitle == term) ?? pending.MinBy(t => t.Title.Length);
    }

    private static string? EntryDetail(TaskItem task, IReadOnlyList<TaskList> allLists, InterpretationContext context)
    {
        var parts = new List<string>();
        if (allLists.FirstOrDefault(l => l.Id == task.ListId) is { } list)
        {
            parts.Add(list.Name);
        }

        if (task.DueAt is { } due)
        {
            parts.Add(due < context.Now ? $"atrasada · {RelativeDay(due, context)}" : RelativeDay(due, context));
        }

        return parts.Count == 0 ? null : string.Join(" · ", parts);
    }

    /// <summary>"hoy a las 18:00", "mañana a las 09:00", "el viernes 18 a las 10:00".</summary>
    private static string RelativeDay(DateTimeOffset moment, InterpretationContext context)
    {
        var local = TimeZoneInfo.ConvertTime(moment, context.TimeZone);
        var day = DateOnly.FromDateTime(local.DateTime);
        var time = local.ToString("HH:mm", CultureInfo.InvariantCulture);
        var dayText = (day.DayNumber - context.Today.DayNumber) switch
        {
            0 => "hoy",
            1 => "mañana",
            -1 => "ayer",
            _ => $"el {day.ToString("dddd d", Spanish)}",
        };
        return $"{dayText} a las {time}";
    }

    private static (DateTimeOffset Start, DateTimeOffset End) DayBounds(DateOnly day, InterpretationContext context)
    {
        var start = day.ToDateTime(TimeOnly.MinValue, DateTimeKind.Unspecified);
        var end = day.AddDays(1).ToDateTime(TimeOnly.MinValue, DateTimeKind.Unspecified);
        return (new DateTimeOffset(start, context.TimeZone.GetUtcOffset(start)), new DateTimeOffset(end, context.TimeZone.GetUtcOffset(end)));
    }

    /// <summary>"pan", "pan y leche", "pan, leche y huevos".</summary>
    private static string JoinNames(IReadOnlyList<string> names) =>
        names.Count == 1 ? names[0] : $"{string.Join(", ", names.Take(names.Count - 1))} y {names[^1]}";

    private static string QuotedNames(List<string> names) => JoinNames([.. names.Select(n => $"«{n}»")]);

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
