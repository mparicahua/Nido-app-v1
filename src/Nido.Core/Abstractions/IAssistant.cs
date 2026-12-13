using Nido.Core.Entities;

namespace Nido.Core.Abstractions;

/// <summary>Qué quiere el usuario con lo que dijo.</summary>
public enum AssistantIntent
{
    Unknown = 0,

    /// <summary>Pregunta por el historial: "¿ya compré aceite?", "¿cuándo pagué la luz?".</summary>
    AskHistory = 1,

    /// <summary>Algo para recordar: "recuerda que las llaves están en el cajón azul".</summary>
    SaveMemory = 2,

    /// <summary>Busca un recuerdo: "¿dónde dejé las llaves?".</summary>
    RecallMemory = 3,

    /// <summary>Tareas nuevas: "agrega pan y leche a compras", "mañana tengo que llamar al dentista".</summary>
    CreateTasks = 4,

    /// <summary>Algo que ya se hizo: "ya compré aceite", "pagué la luz".</summary>
    LogDone = 5,
}

/// <summary>Respuesta del asistente lista para mostrar o leer en voz alta.</summary>
/// <param name="Proposal">
/// Cambios que el asistente propone y que el usuario debe confirmar antes de guardarse
/// (tareas nuevas o cosas hechas). <c>null</c> si la respuesta no propone nada.
/// </param>
/// <param name="UsedLanguageModel">Si la frase la interpretó el modelo de lenguaje (Gemini) y no las reglas locales.</param>
public sealed record AssistantReply(
    string Text,
    AssistantIntent Intent,
    TaskProposal? Proposal = null,
    bool UsedLanguageModel = false);

/// <summary>
/// Interpreta lo que dice el usuario y responde usando los casos de uso de Nido.
/// </summary>
/// <remarks>
/// La implementación es <c>NidoAssistant</c>: entiende la frase con <see cref="IUtteranceInterpreter"/>
/// (Gemini) o, si no está disponible, con reglas locales, y la ejecuta con los casos de uso.
/// </remarks>
public interface IAssistant
{
    /// <param name="source">Canal por el que llegó el mensaje; se guarda en lo que el asistente cree.</param>
    Task<AssistantReply> ReplyAsync(string message, EntitySource source = EntitySource.Assistant, CancellationToken cancellationToken = default);
}
