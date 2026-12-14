using System.Globalization;
using Nido.Core.Abstractions;
using Nido.Core.Common;
using Nido.Core.Entities;

namespace Nido.Core.UseCases.Assistant;

/// <summary>
/// Intérprete local por reglas: entiende un puñado de frases frecuentes sin red ni clave.
/// Es el respaldo cuando Gemini no está configurado o no responde.
/// </summary>
/// <remarks>
/// Trabaja por palabras: cada una conserva su forma original (para los títulos) y una forma
/// normalizada (para comparar sin tildes ni mayúsculas).
/// </remarks>
public static class RuleBasedInterpreter
{
    private static readonly CultureInfo Spanish = CultureInfo.GetCultureInfo("es");

    private static readonly string[][] Fillers = [["oye", "nido"], ["oye"], ["hola", "nido"], ["hola"], ["nido"], ["por", "favor"], ["porfa"]];

    /// <summary>"Recuerda que las llaves están en el cajón azul".</summary>
    private static readonly string[][] MemoryPrefixes =
        [["recuerda", "que"], ["anota", "que"], ["apunta", "que"], ["guarda", "que"], ["acuerdate", "que"]];

    /// <summary>"Agrega pan, leche y huevos a compras": varios elementos separados por comas o "y".</summary>
    private static readonly string[][] ListPrefixes =
        [["agrega"], ["agregar"], ["añade"], ["añadir"], ["anota"], ["apunta"], ["pon"], ["compra"], ["comprar"]];

    /// <summary>"Tengo que llamar al dentista": una sola tarea.</summary>
    private static readonly string[][] SingleTaskPrefixes =
        [["recuerdame", "que"], ["recuerdame"], ["tengo", "que"], ["hay", "que"], ["necesito"], ["debo"]];

    /// <summary>"Recuerda el wifi del depa es nido2026" (forma corta, después de las de tareas).</summary>
    private static readonly string[][] ShortMemoryPrefixes = [["recuerda"], ["guarda"]];

    private static readonly HashSet<string> RecallWords = new(StringComparer.Ordinal) { "donde", "cual" };

    private static readonly HashSet<string> Pronouns = new(StringComparer.Ordinal) { "me", "te", "se", "nos", "le", "les", "lo", "la" };

    private static readonly HashSet<string> Articles = new(StringComparer.Ordinal)
    {
        "el", "la", "los", "las", "un", "una", "unos", "unas", "mi", "mis", "al", "del", "lo",
    };

    /// <summary>Verbos en pasado que, al inicio y sin "ya", indican algo hecho: "pagué la luz".</summary>
    private static readonly HashSet<string> PastVerbs = new(StringComparer.Ordinal)
    {
        "compre", "pague", "hice", "llame", "regue", "saque", "limpie", "lave", "termine", "recogi",
        "tome", "acabe", "cambie", "renove", "mande", "envie", "lleve", "barri", "cocine", "planche",
    };

    /// <summary>"¿Qué tengo hoy?", "¿qué me falta en compras?", "mis pendientes".</summary>
    private static readonly string[][] PendingPrefixes =
    [
        ["dime", "que", "tengo"], ["que", "tengo"], ["que", "me", "falta"], ["que", "falta"], ["que", "hay"],
        ["que", "tareas", "tengo"], ["que", "pendientes", "tengo"], ["mis", "pendientes"], ["mis", "tareas"],
        ["muestrame"], ["ensename"],
    ];

    /// <summary>"Borra la leche", "quita pan y huevos de compras".</summary>
    private static readonly string[][] DeletePrefixes =
        [["borra"], ["borrar"], ["borrame"], ["elimina"], ["eliminar"], ["eliminame"], ["quita"], ["quitar"], ["quitame"]];

    /// <summary>"Cambia pan por pan integral", "mueve el dentista para mañana", "pasa la leche a compras".</summary>
    private static readonly string[][] EditPrefixes =
        [["cambia"], ["cambiar"], ["cambiale"], ["renombra"], ["corrige"], ["mueve"], ["mover"], ["pasa"]];

    private static readonly HashSet<string> PendingFillers = new(StringComparer.Ordinal)
    {
        "que", "hacer", "comprar", "pendiente", "pendientes", "tarea", "tareas", "para", "en", "de", "del",
        "la", "el", "mi", "mis", "lista", "por", "todo", "todas", "todos", "hoy", "mañana", "pasado", "ahora",
    };

    private static readonly HashSet<string> RemovePrepositions = new(StringComparer.Ordinal) { "de", "del", "en" };

    private static readonly HashSet<string> ItemSeparators = new(StringComparer.Ordinal) { "y", "e" };

    private static readonly HashSet<string> ListPrepositions = new(StringComparer.Ordinal) { "a", "al", "en", "para" };

    private static readonly Dictionary<string, DayOfWeek> Weekdays = new(StringComparer.Ordinal)
    {
        ["lunes"] = DayOfWeek.Monday,
        ["martes"] = DayOfWeek.Tuesday,
        ["miercoles"] = DayOfWeek.Wednesday,
        ["jueves"] = DayOfWeek.Thursday,
        ["viernes"] = DayOfWeek.Friday,
        ["sabado"] = DayOfWeek.Saturday,
        ["domingo"] = DayOfWeek.Sunday,
    };

    private static readonly Dictionary<string, int> Months = new(StringComparer.Ordinal)
    {
        ["enero"] = 1, ["febrero"] = 2, ["marzo"] = 3, ["abril"] = 4, ["mayo"] = 5, ["junio"] = 6, ["julio"] = 7,
        ["agosto"] = 8, ["septiembre"] = 9, ["setiembre"] = 9, ["octubre"] = 10, ["noviembre"] = 11, ["diciembre"] = 12,
    };

    /// <summary>Palabras antes de un día: "para el próximo viernes", "este lunes", "al martes".</summary>
    private static readonly HashSet<string> DayLeadWords = new(StringComparer.Ordinal)
    {
        "el", "este", "esta", "proximo", "proxima", "para", "al", "hasta",
    };

    private static readonly Dictionary<string, int> HourWords = new(StringComparer.Ordinal)
    {
        ["una"] = 1, ["uno"] = 1, ["dos"] = 2, ["tres"] = 3, ["cuatro"] = 4, ["cinco"] = 5, ["seis"] = 6,
        ["siete"] = 7, ["ocho"] = 8, ["nueve"] = 9, ["diez"] = 10, ["once"] = 11, ["doce"] = 12,
    };

    public static UtteranceInterpretation Interpret(string utterance, InterpretationContext context)
    {
        ArgumentNullException.ThrowIfNull(utterance);
        ArgumentNullException.ThrowIfNull(context);

        var isQuestion = utterance.Contains('?', StringComparison.Ordinal) || utterance.Contains('¿', StringComparison.Ordinal);
        var words = SkipFillers(Tokenize(utterance));

        var leadingDate = TakeLeadingDate(ref words, context.Today);
        if (words.Count == 0)
        {
            return UtteranceInterpretation.Unknown;
        }

        if (TryStrip(words, MemoryPrefixes, out var memory) && memory.Count > 0)
        {
            return new UtteranceInterpretation(AssistantIntent.SaveMemory, [], Memory: Capitalize(Join(memory)));
        }

        if (TryStrip(words, PendingPrefixes, out var pendingBody))
        {
            return Pending(pendingBody, leadingDate, context);
        }

        if (TryStrip(words, DeletePrefixes, out var deleteBody) && deleteBody.Count > 0)
        {
            return Delete(deleteBody, context);
        }

        if (TryStrip(words, EditPrefixes, out var editBody) && editBody.Count > 0
            && Edit(editBody, context) is { } edit)
        {
            return edit;
        }

        if (TryStrip(words, ListPrefixes, out var listBody) && listBody.Count > 0)
        {
            return Tasks(listBody, splitItems: true, leadingDate, context);
        }

        if (TryStrip(words, SingleTaskPrefixes, out var taskBody) && taskBody.Count > 0)
        {
            return Tasks(taskBody, splitItems: false, leadingDate, context);
        }

        if (TryStrip(words, ShortMemoryPrefixes, out memory) && memory.Count > 0)
        {
            return new UtteranceInterpretation(AssistantIntent.SaveMemory, [], Memory: Capitalize(Join(memory)));
        }

        var text = Join(words);
        if (words.Exists(w => RecallWords.Contains(w.Norm)))
        {
            return new UtteranceInterpretation(AssistantIntent.RecallMemory, [], Query: QuestionTermExtractor.Extract(text));
        }

        if (words[0].Norm == "cuando" || ContainsSequence(words, "ultima", "vez"))
        {
            return new UtteranceInterpretation(AssistantIntent.AskHistory, [], Query: QuestionTermExtractor.Extract(text));
        }

        if (TryTakeDoneBody(words, out var doneBody))
        {
            // Sin entonación no se distingue "ya compré aceite" de "¿ya compré aceite?": sin signos de
            // pregunta se registra como hecho (con confirmación, que además cuenta cuándo fue la última vez).
            var endsWithOrNot = words.Count > 2 && words[^2].Norm == "o" && words[^1].Norm == "no";
            if (isQuestion || endsWithOrNot)
            {
                return new UtteranceInterpretation(AssistantIntent.AskHistory, [], Query: QuestionTermExtractor.Extract(text));
            }

            var done = SplitItems(doneBody)
                .Select(item => new InterpretedTask(Join(item)))
                .ToList();
            return done.Count == 0
                ? UtteranceInterpretation.Unknown
                : new UtteranceInterpretation(AssistantIntent.LogDone, done);
        }

        return UtteranceInterpretation.Unknown;
    }

    internal static string Capitalize(string text) =>
        text.Length == 0 ? text : char.ToUpper(text[0], Spanish) + text[1..];

    /// <summary>
    /// Una línea como tarea, con el día, la hora y si se repite, según lo que diga al final o al inicio:
    /// "pagar el agua el viernes a las 5" → "Pagar el agua", el próximo viernes, 17:00.
    /// </summary>
    public static InterpretedTask ReadTask(string line, InterpretationContext context)
    {
        ArgumentNullException.ThrowIfNull(line);
        ArgumentNullException.ThrowIfNull(context);

        var words = SkipFillers(Tokenize(line));
        var leadingDate = TakeLeadingDate(ref words, context.Today);
        var (date, time, repeat) = TakeTrailingWhen(ref words, context.Today);
        var title = Join(words);
        return new InterpretedTask(Capitalize(title.Length == 0 ? line.Trim() : title), null, date ?? leadingDate, time, repeat);
    }

    private static UtteranceInterpretation Tasks(List<Word> body, bool splitItems, DateOnly? leadingDate, InterpretationContext context)
    {
        var (dueDate, dueTime, repeat) = TakeTrailingWhen(ref body, context.Today);
        dueDate ??= leadingDate;
        var listName = TakeListSuffix(ref body, context.ListNames);

        var items = splitItems ? SplitItems(body) : [StripLeadingArticles(body)];
        var tasks = items
            .Where(item => item.Count > 0)
            .Select(item => new InterpretedTask(Capitalize(Join(item)), listName, dueDate, dueTime, repeat))
            .ToList();

        return tasks.Count == 0
            ? UtteranceInterpretation.Unknown
            : new UtteranceInterpretation(AssistantIntent.CreateTasks, tasks);
    }

    /// <summary>Lo que sigue a "qué tengo": el día ("hoy", "mañana") y la lista ("en compras").</summary>
    private static UtteranceInterpretation Pending(List<Word> body, DateOnly? leadingDate, InterpretationContext context)
    {
        var day = leadingDate;
        if (ContainsSequence(body, "pasado", "mañana"))
        {
            day = context.Today.AddDays(2);
        }
        else if (body.Exists(w => w.Norm == "mañana"))
        {
            day = context.Today.AddDays(1);
        }
        else if (body.Exists(w => w.Norm is "hoy" or "ahora"))
        {
            day = context.Today;
        }

        // Una lista que existe, en cualquier parte de la frase ("¿qué tengo en compras para hoy?").
        var norms = body.ConvertAll(w => w.Norm);
        string? listName = null;
        foreach (var name in context.ListNames.OrderByDescending(n => n.Length))
        {
            var nameWords = Tokenize(name).ConvertAll(w => w.Norm);
            if (nameWords.Count > 0 && Enumerable.Range(0, Math.Max(0, norms.Count - nameWords.Count + 1))
                    .Any(i => norms.Skip(i).Take(nameWords.Count).SequenceEqual(nameWords)))
            {
                listName = name;
                break;
            }
        }

        // Una lista que no existe ("¿qué tengo en ferretería?"): el asistente dirá cuáles hay.
        if (listName is null)
        {
            var rest = body.Where(w => !PendingFillers.Contains(w.Norm)).ToList();
            var named = body.Exists(w => w.Norm is "en" or "lista");
            if (named && rest.Count > 0)
            {
                listName = Join(rest);
            }
        }

        return new UtteranceInterpretation(AssistantIntent.QueryPending, [], ListName: listName, Day: listName is null ? day : null);
    }

    /// <summary>"la leche", "pan y huevos de compras", "la tarea de llamar al dentista".</summary>
    private static UtteranceInterpretation Delete(List<Word> body, InterpretationContext context)
    {
        var listName = TakeListSuffix(ref body, context.ListNames, RemovePrepositions);
        var tasks = SplitItems(body)
            .Select(SkipTaskWord)
            .Where(item => item.Count > 0)
            .Select(item => new InterpretedTask(Join(item), listName))
            .ToList();

        return tasks.Count == 0
            ? UtteranceInterpretation.Unknown
            : new UtteranceInterpretation(AssistantIntent.DeleteTasks, tasks);
    }

    /// <summary>
    /// "pan por pan integral" (nuevo título) o "el dentista para mañana", "la leche a compras"
    /// (nueva fecha o lista). <c>null</c> si no se entiende qué cambiar.
    /// </summary>
    private static UtteranceInterpretation? Edit(List<Word> body, InterpretationContext context)
    {
        var porIndex = body.FindIndex(w => w.Norm == "por");
        if (porIndex > 0 && porIndex < body.Count - 1)
        {
            var target = SkipTaskWord(StripLeadingArticles(body[..porIndex]));
            var newTitle = StripLeadingArticles(body[(porIndex + 1)..]);
            return target.Count == 0 || newTitle.Count == 0
                ? null
                : new UtteranceInterpretation(AssistantIntent.EditTask, [new InterpretedTask(Capitalize(Join(newTitle)))], Query: Join(target));
        }

        var date = TakeTrailingDate(ref body, context.Today);
        while (body.Count > 1 && body[^1].Norm is "a" or "al" or "para")
        {
            body = body[..^1];
        }

        var listName = date is null ? TakeListSuffix(ref body, context.ListNames, ListPrepositions) : null;
        if (date is null && listName is null)
        {
            return null;
        }

        var task = SkipTaskWord(StripLeadingArticles(body));
        return task.Count == 0
            ? null
            : new UtteranceInterpretation(AssistantIntent.EditTask, [new InterpretedTask(string.Empty, listName, date)], Query: Join(task));
    }

    /// <summary>"tarea de llamar al dentista" → "llamar al dentista".</summary>
    private static List<Word> SkipTaskWord(List<Word> words)
    {
        if (words.Count > 2 && words[0].Norm is "tarea" && words[1].Norm is "de")
        {
            return words[2..];
        }

        return words;
    }

    /// <summary>"ya compré el aceite y el pan" → "el aceite y el pan"; "pagué la luz" → "la luz".</summary>
    private static bool TryTakeDoneBody(List<Word> words, out List<Word> body)
    {
        var start = 0;
        var yaIndex = words.FindIndex(w => w.Norm == "ya");
        if (yaIndex >= 0)
        {
            start = yaIndex + 1;
        }

        while (start < words.Count && Pronouns.Contains(words[start].Norm))
        {
            start++;
        }

        if (start < words.Count && (yaIndex >= 0 || PastVerbs.Contains(words[start].Norm)))
        {
            // Después de "ya" viene el verbo ("ya fumigué la casa"), aunque no esté en la lista conocida.
            body = words[(start + 1)..];
            return true;
        }

        body = [];
        return false;
    }

    private static List<List<Word>> SplitItems(List<Word> words)
    {
        var items = new List<List<Word>>();
        var current = new List<Word>();

        foreach (var word in words)
        {
            if (ItemSeparators.Contains(word.Norm))
            {
                Flush();
                continue;
            }

            current.Add(word);
            if (word.Original.EndsWith(',') || word.Original.EndsWith(';'))
            {
                Flush();
            }
        }

        Flush();
        return items;

        void Flush()
        {
            var item = StripLeadingArticles(current);
            if (item.Count > 0)
            {
                items.Add(item);
            }

            current = [];
        }
    }

    private static List<Word> StripLeadingArticles(List<Word> words)
    {
        var start = 0;
        while (start < words.Count - 1 && Articles.Contains(words[start].Norm))
        {
            start++;
        }

        return words[start..];
    }

    /// <summary>"… a la lista de compras", "… a compras", "… en la casa" (si esa lista existe).</summary>
    private static string? TakeListSuffix(ref List<Word> words, IReadOnlyList<string> listNames) =>
        TakeListSuffix(ref words, listNames, ListPrepositions);

    private static string? TakeListSuffix(ref List<Word> words, IReadOnlyList<string> listNames, HashSet<string> prepositions)
    {
        // Forma explícita: "a la lista de compras", "en mi lista del súper".
        var listIndex = words.FindLastIndex(w => w.Norm == "lista");
        if (listIndex >= 2 && listIndex < words.Count - 1
            && words[listIndex - 1].Norm is "la" or "mi"
            && prepositions.Contains(words[listIndex - 2].Norm))
        {
            var nameStart = listIndex + 1;
            while (nameStart < words.Count - 1 && words[nameStart].Norm is "de" or "del" or "la" or "el")
            {
                nameStart++;
            }

            var name = Join(words[nameStart..]);
            words = words[..(listIndex - 2)];
            return name;
        }

        // Forma corta con una lista existente: "a compras", "en la casa".
        foreach (var listName in listNames.OrderByDescending(n => n.Length))
        {
            var nameWords = Tokenize(listName).ConvertAll(w => w.Norm);
            if (nameWords.Count == 0 || words.Count <= nameWords.Count + 1)
            {
                continue;
            }

            var nameStart = words.Count - nameWords.Count;
            if (!words[nameStart..].Select(w => w.Norm).SequenceEqual(nameWords))
            {
                continue;
            }

            var cut = nameStart;
            if (cut > 1 && Articles.Contains(words[cut - 1].Norm))
            {
                cut--;
            }

            if (cut > 1 && prepositions.Contains(words[cut - 1].Norm))
            {
                words = words[..(cut - 1)];
                return listName;
            }
        }

        return null;
    }

    private static DateOnly? TakeLeadingDate(ref List<Word> words, DateOnly today)
    {
        if (StartsWith(words, "pasado", "mañana") && words.Count > 2)
        {
            words = words[2..];
            return today.AddDays(2);
        }

        if ((StartsWith(words, "mañana") || StartsWith(words, "hoy")) && words.Count > 1)
        {
            var date = words[0].Norm == "hoy" ? today : today.AddDays(1);
            words = words[1..];
            return date;
        }

        return null;
    }

    private static DateOnly? TakeTrailingDate(ref List<Word> words, DateOnly today)
    {
        int offset;
        int length;
        if (EndsWith(words, "pasado", "mañana"))
        {
            (offset, length) = (2, 2);
        }
        else if (EndsWith(words, "mañana"))
        {
            (offset, length) = (1, 1);
        }
        else if (EndsWith(words, "hoy"))
        {
            (offset, length) = (0, 1);
        }
        else
        {
            return null;
        }

        var cut = words.Count - length;
        if (cut > 0 && words[cut - 1].Norm == "para")
        {
            cut--;
        }

        if (cut == 0)
        {
            return null;
        }

        words = words[..cut];
        return today.AddDays(offset);
    }

    /// <summary>
    /// Quita del final el día, la hora y cada cuánto se repite, en cualquier orden: "… el viernes a las 5",
    /// "… a las 8 de la mañana mañana", "… todos los lunes a las 8". Nunca deja la frase vacía.
    /// </summary>
    private static (DateOnly? Date, TimeOnly? Time, TaskRepeat? Repeat) TakeTrailingWhen(ref List<Word> words, DateOnly today)
    {
        DateOnly? date = null;
        TimeOnly? time = null;
        TaskRepeat? repeat = null;
        for (var i = 0; i < 3; i++)
        {
            if (time is null && TakeTrailingTime(ref words) is { } foundTime)
            {
                time = foundTime;
                continue;
            }

            if (repeat is null && TakeTrailingRepeat(ref words, today, out var firstDate) is { } foundRepeat)
            {
                repeat = foundRepeat;
                date ??= firstDate;
                continue;
            }

            if (date is null && (TakeTrailingDate(ref words, today) ?? TakeTrailingDay(ref words, today)) is { } foundDate)
            {
                date = foundDate;
                continue;
            }

            break;
        }

        return (date, time, repeat);
    }

    /// <summary>
    /// "… todos los días", "… de lunes a viernes", "… todos los lunes", "… cada semana", "… cada mes",
    /// "… el 5 de cada mes". Devuelve también el primer día que toca, si se sabe.
    /// </summary>
    private static TaskRepeat? TakeTrailingRepeat(ref List<Word> words, DateOnly today, out DateOnly? firstDate)
    {
        firstDate = null;
        int length;
        TaskRepeat repeat;

        if (EndsWith(words, "todos", "los", "dias") || EndsWith(words, "cada", "dia") || EndsWith(words, "a", "diario"))
        {
            (repeat, length) = (TaskRepeat.Daily, words[^1].Norm == "diario" ? 2 : words[^2].Norm == "cada" ? 2 : 3);
        }
        else if (EndsWith(words, "diario") || EndsWith(words, "diariamente"))
        {
            (repeat, length) = (TaskRepeat.Daily, 1);
        }
        else if (EndsWith(words, "de", "lunes", "a", "viernes"))
        {
            (repeat, length) = (TaskRepeat.Weekdays, 4);
        }
        else if (EndsWith(words, "entre", "semana"))
        {
            (repeat, length) = (TaskRepeat.Weekdays, 2);
        }
        else if (EndsWith(words, "cada", "semana") || EndsWith(words, "todas", "las", "semanas"))
        {
            (repeat, length) = (TaskRepeat.Weekly, words[^2].Norm == "cada" ? 2 : 3);
        }
        else if (EndsWith(words, "cada", "mes") || EndsWith(words, "todos", "los", "meses"))
        {
            if (words.Count >= 5 && words[^2].Norm == "cada" && words[^3].Norm == "de"
                && int.TryParse(words[^4].Norm, NumberStyles.None, CultureInfo.InvariantCulture, out var dayOfMonth)
                && dayOfMonth is >= 1 and <= 31)
            {
                // "el 5 de cada mes".
                firstDate = NextDayOfMonth(today, dayOfMonth);
                (repeat, length) = (TaskRepeat.Monthly, words[^5].Norm is "el" or "los" ? 5 : 4);
            }
            else
            {
                (repeat, length) = (TaskRepeat.Monthly, words[^2].Norm == "cada" ? 2 : 3);
            }
        }
        else if (words.Count >= 2 && Weekdays.TryGetValue(Singular(words[^1].Norm), out var weekday)
                 && (words[^2].Norm == "cada" || (words.Count >= 3 && words[^3].Norm == "todos" && words[^2].Norm == "los")))
        {
            // "todos los lunes", "cada sábado": empieza el próximo (o hoy, si hoy es ese día).
            var ahead = ((int)weekday - (int)today.DayOfWeek + 7) % 7;
            firstDate = today.AddDays(ahead);
            (repeat, length) = (TaskRepeat.Weekly, words[^2].Norm == "cada" ? 2 : 3);
        }
        else
        {
            return null;
        }

        var cut = words.Count - length;
        if (cut <= 0)
        {
            firstDate = null;
            return null;
        }

        words = words[..cut];
        return repeat;
    }

    /// <summary>"sabados" → "sabado", "domingos" → "domingo" (lunes a viernes no cambian).</summary>
    private static string Singular(string norm) =>
        norm is "sabados" or "domingos" ? norm[..^1] : norm;

    private static DateOnly NextDayOfMonth(DateOnly today, int day)
    {
        var month = new DateOnly(today.Year, today.Month, 1);
        if (day < today.Day)
        {
            month = month.AddMonths(1);
        }

        return new DateOnly(month.Year, month.Month, Math.Min(day, DateTime.DaysInMonth(month.Year, month.Month)));
    }

    /// <summary>"… a las 5", "… a las 5:30 pm", "… a las 8 y media de la noche", "… a la una".</summary>
    private static TimeOnly? TakeTrailingTime(ref List<Word> words)
    {
        for (var start = words.Count - 2; start >= 1; start--)
        {
            if (words[start].Norm != "a" || words[start + 1].Norm is not ("las" or "la"))
            {
                continue;
            }

            if (ParseTime(words[(start + 2)..]) is { } time)
            {
                words = words[..start];
                return time;
            }
        }

        // "… 5pm" o "… 17:30" sin "a las".
        if (words.Count > 1 && words[^1].Original.Any(char.IsAsciiDigit)
            && (words[^1].Original.Contains(':', StringComparison.Ordinal) || words[^1].Norm.EndsWith("pm", StringComparison.Ordinal) || words[^1].Norm.EndsWith("am", StringComparison.Ordinal))
            && ParseTime(words[^1..]) is { } bare)
        {
            words = words[..^1];
            return bare;
        }

        return null;
    }

    /// <summary>Lee una hora que ocupa todas las palabras dadas, o <c>null</c>.</summary>
    private static TimeOnly? ParseTime(List<Word> words)
    {
        if (words.Count == 0)
        {
            return null;
        }

        // "5", "5:30", "17:00", "5pm", "5:30pm", "cinco".
        var first = new string([.. words[0].Original.Where(c => char.IsAsciiDigit(c) || c is ':' || char.IsAsciiLetter(c))]);
        string? meridiem = null;
        if (first.EndsWith("pm", StringComparison.OrdinalIgnoreCase) || first.EndsWith("am", StringComparison.OrdinalIgnoreCase))
        {
            meridiem = first.EndsWith("pm", StringComparison.OrdinalIgnoreCase) ? "pm" : "am";
            first = first[..^2];
        }

        var hour = 0;
        var minute = 0;
        var parts = first.Split(':');
        var isNumber = parts.Length is 1 or 2
            && int.TryParse(parts[0], NumberStyles.None, CultureInfo.InvariantCulture, out hour)
            && (parts.Length == 1 || (parts[1].Length == 2 && int.TryParse(parts[1], NumberStyles.None, CultureInfo.InvariantCulture, out minute)));
        if (!isNumber)
        {
            if (meridiem is not null || !HourWords.TryGetValue(words[0].Norm, out hour))
            {
                return null;
            }

            minute = 0;
        }

        var rest = words[1..].Select(w => w.Norm).ToList();
        if (rest.Count >= 2 && rest[0] == "y")
        {
            int? extra = rest[1] switch
            {
                "media" => 30,
                "cuarto" => 15,
                _ => int.TryParse(rest[1], NumberStyles.None, CultureInfo.InvariantCulture, out var m) && m < 60 ? m : null,
            };
            if (extra is null || minute != 0)
            {
                return null;
            }

            minute = extra.Value;
            rest = rest[2..];
        }

        if (rest.Count >= 2 && rest[0] == "en" && rest[1] == "punto")
        {
            rest = rest[2..];
        }

        if (rest.Count == 1 && rest[0] is "am" or "pm" && meridiem is null)
        {
            meridiem = rest[0];
            rest = [];
        }
        else if (rest.Count == 3 && rest[0] == "de" && rest[1] == "la" && rest[2] is "mañana" or "madrugada" or "tarde" or "noche")
        {
            meridiem = rest[2] is "mañana" or "madrugada" ? "am" : rest[2] == "noche" ? "noche" : "pm";
            rest = [];
        }
        else if (rest.Count == 2 && rest[0] == "del" && rest[1] == "mediodia")
        {
            meridiem = "pm";
            rest = [];
        }

        if (rest.Count > 0 || hour > 23 || minute > 59)
        {
            return null;
        }

        hour = meridiem switch
        {
            "am" => hour == 12 ? 0 : hour,
            "noche" when hour == 12 => 0,
            "pm" or "noche" when hour < 12 => hour + 12,
            // Sin "de la mañana" ni "pm", de 1 a 6 se entiende por la tarde: "pagar el agua a las 5".
            null when hour is >= 1 and <= 6 => hour + 12,
            _ => hour,
        };

        return hour > 23 ? null : new TimeOnly(hour, minute);
    }

    /// <summary>"… el viernes", "… este lunes", "… el próximo martes", "… para el 20 de diciembre".</summary>
    private static DateOnly? TakeTrailingDay(ref List<Word> words, DateOnly today)
    {
        int cut;
        DateOnly date;
        if (words.Count > 0 && Weekdays.TryGetValue(words[^1].Norm, out var weekday))
        {
            var ahead = ((int)weekday - (int)today.DayOfWeek + 7) % 7;
            date = today.AddDays(ahead == 0 ? 7 : ahead);
            cut = words.Count - 1;
        }
        else if (words.Count >= 3
                 && Months.TryGetValue(words[^1].Norm, out var month)
                 && words[^2].Norm == "de"
                 && int.TryParse(words[^3].Norm, NumberStyles.None, CultureInfo.InvariantCulture, out var day)
                 && day >= 1 && day <= DateTime.DaysInMonth(today.Year, month))
        {
            date = new DateOnly(today.Year, month, day);
            if (date < today)
            {
                date = date.AddYears(1);
            }

            cut = words.Count - 3;
        }
        else
        {
            return null;
        }

        // "la reunión del lunes" es el nombre de la tarea, no su fecha.
        if (cut > 0 && words[cut - 1].Norm is "del" or "de")
        {
            return null;
        }

        var lead = 0;
        while (lead < 3 && cut - lead - 1 >= 0 && DayLeadWords.Contains(words[cut - lead - 1].Norm))
        {
            lead++;
        }

        // "el" solo se quita si va pegado al día; nunca se deja la frase vacía.
        cut -= lead;
        if (cut <= 0)
        {
            return null;
        }

        words = words[..cut];
        return date;
    }

    private static bool TryStrip(List<Word> words, string[][] prefixes, out List<Word> rest)
    {
        foreach (var prefix in prefixes)
        {
            if (StartsWith(words, prefix))
            {
                rest = words[prefix.Length..];
                return true;
            }
        }

        rest = [];
        return false;
    }

    private static List<Word> SkipFillers(List<Word> words)
    {
        var changed = true;
        while (changed)
        {
            changed = false;
            foreach (var filler in Fillers)
            {
                if (words.Count > filler.Length && StartsWith(words, filler))
                {
                    words = words[filler.Length..];
                    changed = true;
                    break;
                }
            }
        }

        return words;
    }

    private static bool StartsWith(List<Word> words, params string[] sequence) =>
        words.Count >= sequence.Length && sequence.Select((s, i) => words[i].Norm == s).All(match => match);

    private static bool EndsWith(List<Word> words, params string[] sequence) =>
        words.Count >= sequence.Length && sequence.Select((s, i) => words[words.Count - sequence.Length + i].Norm == s).All(match => match);

    private static bool ContainsSequence(List<Word> words, string first, string second) =>
        Enumerable.Range(0, Math.Max(0, words.Count - 1)).Any(i => words[i].Norm == first && words[i + 1].Norm == second);

    private static List<Word> Tokenize(string text) =>
    [
        .. text.Split([' ', '\t', '\n', '\r'], StringSplitOptions.RemoveEmptyEntries)
            .Select(token => new Word(token, NormalizeWord(token)))
            .Where(word => word.Norm.Length > 0),
    ];

    private static string NormalizeWord(string token) =>
        new([.. TextNormalizer.Normalize(token).Where(char.IsLetterOrDigit)]);

    private static string Join(IEnumerable<Word> words) =>
        string.Join(' ', words.Select(w => w.Original)).Trim(' ', '¿', '?', '¡', '!', '.', ',', ';', ':', '«', '»', '"');

    private readonly record struct Word(string Original, string Norm);
}
