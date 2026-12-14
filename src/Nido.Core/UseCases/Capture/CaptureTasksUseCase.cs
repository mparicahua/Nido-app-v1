using Nido.Core.Abstractions;
using Nido.Core.Entities;
using Nido.Core.UseCases.Assistant;

namespace Nido.Core.UseCases.Capture;

/// <summary>Cómo terminó una captura.</summary>
public enum CaptureStatus
{
    /// <summary>Se encontraron tareas.</summary>
    Found = 0,

    /// <summary>No había tareas que leer.</summary>
    NothingFound = 1,

    /// <summary>Leer una foto necesita la clave de Gemini.</summary>
    NeedsLanguageModel = 2,

    /// <summary>La clave de Gemini no funcionó.</summary>
    InvalidKey = 3,

    /// <summary>Sin conexión o el servicio no respondió.</summary>
    Unavailable = 4,
}

/// <summary>Tareas encontradas, listas para que el usuario las revise y las agende.</summary>
/// <param name="Detail">Por qué falló Gemini: no se pudo leer la foto, o el texto se leyó sin Gemini.</param>
public sealed record CaptureResult(CaptureStatus Status, IReadOnlyList<ProposedTask> Items, string? Detail = null);

/// <summary>
/// Pantalla Capturar: saca tareas de un texto pegado o de la foto de una nota. No guarda nada:
/// el usuario revisa la lista y la agenda con <see cref="ApplyTaskProposalUseCase"/>.
/// </summary>
public sealed class CaptureTasksUseCase(
    IUtteranceInterpreter interpreter,
    INoteReader noteReader,
    ITaskListRepository lists,
    TimeProvider timeProvider)
{
    /// <summary>Largo máximo del texto que se interpreta.</summary>
    public const int MaxTextLength = 2000;

    /// <summary>Cuántas tareas muestra como máximo una captura.</summary>
    public const int MaxItems = 20;

    private static readonly char[] BulletChars = ['-', '–', '•', '*', '·', '□', '☐', '>'];

    /// <summary>
    /// Tareas de un texto (una lista pegada, una nota). Con Gemini se entiende entero; sin clave,
    /// cada línea es una tarea y las reglas locales sacan la lista, el día y la hora que mencione.
    /// </summary>
    public async Task<CaptureResult> FromTextAsync(string text, CancellationToken cancellationToken = default)
    {
        var trimmed = (text ?? string.Empty).Trim();
        if (trimmed.Length == 0)
        {
            return new CaptureResult(CaptureStatus.NothingFound, []);
        }

        if (trimmed.Length > MaxTextLength)
        {
            trimmed = trimmed[..MaxTextLength];
        }

        var (allLists, context) = await ContextAsync(cancellationToken);

        var result = await interpreter.InterpretAsync(trimmed, context, cancellationToken);
        if (result is { Status: InterpretationStatus.Interpreted, Interpretation: { Intent: AssistantIntent.CreateTasks, Tasks.Count: > 0 } interpretation })
        {
            return Build(interpretation.Tasks, allLists, context);
        }

        // Sin Gemini se lee línea por línea. Si Gemini falló (y no es que falte la clave), se dice por qué,
        // para que el usuario revise fechas y horas.
        var built = Build(ReadLines(trimmed, context), allLists, context);
        var detail = result.Status switch
        {
            InterpretationStatus.InvalidKey => "tu clave de Gemini no funcionó",
            InterpretationStatus.Unavailable => result.Detail ?? "Gemini no respondió",
            _ => null,
        };
        return built with { Detail = detail };
    }

    /// <summary>Tareas escritas en una foto. Necesita la clave de Gemini.</summary>
    public async Task<CaptureResult> FromPhotoAsync(NoteImage image, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(image);

        var (allLists, context) = await ContextAsync(cancellationToken);
        var result = await noteReader.ReadAsync(image, context, cancellationToken);

        return result.Status switch
        {
            InterpretationStatus.Interpreted => Build(result.Tasks, allLists, context),
            InterpretationStatus.NotConfigured => new CaptureResult(CaptureStatus.NeedsLanguageModel, []),
            InterpretationStatus.InvalidKey => new CaptureResult(CaptureStatus.InvalidKey, []),
            _ => new CaptureResult(CaptureStatus.Unavailable, [], result.Detail),
        };
    }

    /// <summary>
    /// Sin Gemini: cada línea es una tarea (sin viñetas ni números). Si las reglas entienden la línea
    /// como tareas ("agrega pan y leche a compras"), se usan sus tareas, con lista y fecha.
    /// </summary>
    internal static List<InterpretedTask> ReadLines(string text, InterpretationContext context)
    {
        var tasks = new List<InterpretedTask>();
        foreach (var raw in text.Split('\n'))
        {
            var line = StripBullet(raw);
            if (line.Length == 0)
            {
                continue;
            }

            var interpretation = RuleBasedInterpreter.Interpret(line, context);
            if (interpretation is { Intent: AssistantIntent.CreateTasks, Tasks.Count: > 0 })
            {
                tasks.AddRange(interpretation.Tasks);
            }
            else
            {
                tasks.Add(RuleBasedInterpreter.ReadTask(line, context));
            }
        }

        return tasks;
    }

    private static string StripBullet(string line)
    {
        var text = line.Trim().TrimStart(BulletChars).Trim();

        // "1." o "2)" al inicio de una lista numerada.
        var digits = 0;
        while (digits < text.Length && char.IsAsciiDigit(text[digits]))
        {
            digits++;
        }

        if (digits is > 0 and <= 2 && digits < text.Length && text[digits] is '.' or ')')
        {
            text = text[(digits + 1)..].Trim();
        }

        return text;
    }

    private static CaptureResult Build(IReadOnlyList<InterpretedTask> found, IReadOnlyList<TaskList> allLists, InterpretationContext context)
    {
        var items = TaskProposalBuilder.CreateItems(found.Take(MaxItems), allLists, context);
        return new CaptureResult(items.Count == 0 ? CaptureStatus.NothingFound : CaptureStatus.Found, items);
    }

    private async Task<(IReadOnlyList<TaskList> Lists, InterpretationContext Context)> ContextAsync(CancellationToken cancellationToken)
    {
        var allLists = await lists.GetAllAsync(cancellationToken);
        var context = new InterpretationContext(
            timeProvider.GetUtcNow(),
            timeProvider.LocalTimeZone,
            [.. allLists.Select(l => l.Name)]);
        return (allLists, context);
    }
}
