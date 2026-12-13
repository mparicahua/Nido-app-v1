using Nido.Core.Entities;

namespace Nido.Core.Abstractions;

public enum AssistantIntent
{
    Unknown = 0,
    AskHistory = 1,
    SaveMemory = 2,
    RecallMemory = 3,
}

/// <summary>Respuesta del asistente lista para mostrar o leer en voz alta.</summary>
public sealed record AssistantReply(string Text, AssistantIntent Intent);

/// <summary>
/// Interpreta lo que dice el usuario y responde usando los casos de uso de Nido.
/// </summary>
/// <remarks>
/// Fase 0: <c>RuleBasedAssistant</c> (reglas locales, sin red).
/// Fase posterior: una implementación en Nido.Infrastructure que use Gemini para entender la
/// intención y delegue en los mismos casos de uso; la interfaz de la app no cambia.
/// </remarks>
public interface IAssistant
{
    /// <param name="source">Canal por el que llegó el mensaje; se guarda en lo que el asistente cree.</param>
    Task<AssistantReply> ReplyAsync(string message, EntitySource source = EntitySource.Assistant, CancellationToken cancellationToken = default);
}
