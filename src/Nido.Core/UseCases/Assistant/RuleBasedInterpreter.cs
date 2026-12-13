using System.Globalization;
using Nido.Core.Abstractions;
using Nido.Core.Common;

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

    private static readonly HashSet<string> ItemSeparators = new(StringComparer.Ordinal) { "y", "e" };

    private static readonly HashSet<string> ListPrepositions = new(StringComparer.Ordinal) { "a", "al", "en", "para" };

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

    private static UtteranceInterpretation Tasks(List<Word> body, bool splitItems, DateOnly? leadingDate, InterpretationContext context)
    {
        var dueDate = TakeTrailingDate(ref body, context.Today) ?? leadingDate;
        var listName = TakeListSuffix(ref body, context.ListNames);

        var items = splitItems ? SplitItems(body) : [StripLeadingArticles(body)];
        var tasks = items
            .Where(item => item.Count > 0)
            .Select(item => new InterpretedTask(Capitalize(Join(item)), listName, dueDate))
            .ToList();

        return tasks.Count == 0
            ? UtteranceInterpretation.Unknown
            : new UtteranceInterpretation(AssistantIntent.CreateTasks, tasks);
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
    private static string? TakeListSuffix(ref List<Word> words, IReadOnlyList<string> listNames)
    {
        // Forma explícita: "a la lista de compras", "en mi lista del súper".
        var listIndex = words.FindLastIndex(w => w.Norm == "lista");
        if (listIndex >= 2 && listIndex < words.Count - 1
            && words[listIndex - 1].Norm is "la" or "mi"
            && ListPrepositions.Contains(words[listIndex - 2].Norm))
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

            if (cut > 1 && ListPrepositions.Contains(words[cut - 1].Norm))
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
