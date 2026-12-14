using Nido.Core.Entities;

namespace Nido.Core.Abstractions;

/// <summary>Una tarea tal como la entendió el intérprete, antes de resolverla contra los datos.</summary>
/// <param name="Title">Texto de la tarea ("Comprar pan") o, para <see cref="AssistantIntent.LogDone"/>, lo que se hizo ("aceite").</param>
/// <param name="ListName">Lista mencionada ("compras"), si la hay.</param>
/// <param name="DueDate">Fecha local de vencimiento, si se mencionó.</param>
/// <param name="DueTime">Hora local, si se mencionó.</param>
/// <param name="Repeat">Cada cuánto se repite ("todos los lunes"); <c>null</c> si no lo dice.</param>
public sealed record InterpretedTask(string Title, string? ListName = null, DateOnly? DueDate = null, TimeOnly? DueTime = null, TaskRepeat? Repeat = null);

/// <summary>Salida estructurada del intérprete: intención, tareas y consulta.</summary>
/// <param name="Tasks">
/// Tareas nuevas, cosas hechas o tareas a borrar. Para <see cref="AssistantIntent.EditTask"/>, un solo
/// elemento con los valores nuevos (título vacío si el título no cambia).
/// </param>
/// <param name="Query">
/// Término para <see cref="AssistantIntent.AskHistory"/> o <see cref="AssistantIntent.RecallMemory"/>
/// ("aceite", "llaves"); para <see cref="AssistantIntent.EditTask"/>, la tarea que se cambia ("pan").
/// </param>
/// <param name="Memory">Texto a guardar para <see cref="AssistantIntent.SaveMemory"/>.</param>
/// <param name="ListName">Lista consultada en <see cref="AssistantIntent.QueryPending"/> ("compras").</param>
/// <param name="Day">Día consultado en <see cref="AssistantIntent.QueryPending"/> ("hoy", "mañana").</param>
/// <param name="Reply">Respuesta libre para <see cref="AssistantIntent.Chat"/>.</param>
/// <param name="Options">Respuestas cortas que el usuario podría elegir (para el chat).</param>
public sealed record UtteranceInterpretation(
    AssistantIntent Intent,
    IReadOnlyList<InterpretedTask> Tasks,
    string? Query = null,
    string? Memory = null,
    string? ListName = null,
    DateOnly? Day = null,
    string? Reply = null,
    IReadOnlyList<string>? Options = null)
{
    public static UtteranceInterpretation Unknown { get; } = new(AssistantIntent.Unknown, []);
}

/// <summary>Un intercambio de la conversación: lo que dijo el usuario y lo que respondió Nido.</summary>
public sealed record ConversationTurn(string UserText, string ReplyText, DateTimeOffset At);

/// <summary>Lo que el intérprete necesita saber para entender fechas, listas y referencias.</summary>
/// <param name="Now">Momento actual.</param>
/// <param name="TimeZone">Zona horaria del usuario (para "mañana", "el viernes").</param>
/// <param name="ListNames">Listas existentes, para asignar las tareas a la correcta.</param>
/// <param name="RecentTurns">
/// Lo último que se habló (por voz o por escrito), para entender "bórrala" o "y también huevos".
/// </param>
public sealed record InterpretationContext(
    DateTimeOffset Now,
    TimeZoneInfo TimeZone,
    IReadOnlyList<string> ListNames,
    IReadOnlyList<ConversationTurn>? RecentTurns = null)
{
    public DateOnly Today => DateOnly.FromDateTime(TimeZoneInfo.ConvertTime(Now, TimeZone).DateTime);
}

public enum InterpretationStatus
{
    /// <summary>La frase se interpretó.</summary>
    Interpreted = 0,

    /// <summary>No hay clave configurada: se usan las reglas locales.</summary>
    NotConfigured = 1,

    /// <summary>El servicio rechazó la clave.</summary>
    InvalidKey = 2,

    /// <summary>Sin conexión, tiempo agotado, error del servicio o respuesta inválida.</summary>
    Unavailable = 3,
}

/// <param name="Detail">
/// Por qué falló, en pocas palabras ("Gemini respondió 400: …"), para mostrarlo cuando no hay respaldo
/// local (leer una foto). Nunca incluye la clave.
/// </param>
public sealed record InterpretationResult(InterpretationStatus Status, UtteranceInterpretation? Interpretation = null, string? Detail = null)
{
    public static InterpretationResult NotConfigured { get; } = new(InterpretationStatus.NotConfigured);

    public static InterpretationResult InvalidKey { get; } = new(InterpretationStatus.InvalidKey);

    public static InterpretationResult Unavailable { get; } = new(InterpretationStatus.Unavailable);

    /// <summary>El servicio no respondió bien, con el motivo.</summary>
    public static InterpretationResult Failed(string detail) => new(InterpretationStatus.Unavailable, null, detail);

    public static InterpretationResult Interpreted(UtteranceInterpretation interpretation) =>
        new(InterpretationStatus.Interpreted, interpretation ?? throw new ArgumentNullException(nameof(interpretation)));
}

/// <summary>
/// Convierte una frase en lenguaje natural en una intención estructurada.
/// </summary>
/// <remarks>
/// La implementación con Gemini vive en Nido.Infrastructure. Si no puede responder (sin clave,
/// sin red, error), devuelve un estado distinto de <see cref="InterpretationStatus.Interpreted"/>
/// y el asistente usa las reglas locales: nunca lanza por fallos del servicio.
/// </remarks>
public interface IUtteranceInterpreter
{
    Task<InterpretationResult> InterpretAsync(string utterance, InterpretationContext context, CancellationToken cancellationToken = default);
}
