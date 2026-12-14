using Nido.Core.Abstractions;

namespace Nido.Core.UseCases.Assistant;

/// <summary>
/// Lo último que se habló con Nido, por voz o por escrito. Es la memoria corta del asistente: el
/// chat y la voz comparten esta misma instancia, así que "bórrala" o "y también huevos" se entienden
/// igual en los dos lados.
/// </summary>
/// <remarks>
/// Vive solo en memoria (no se guarda en la base) y olvida lo que tiene más de
/// <see cref="MaxAge"/>: una frase de ayer no debe cambiar cómo se entiende una de hoy.
/// </remarks>
public sealed class ConversationMemory(TimeProvider timeProvider)
{
    public const int MaxTurns = 6;

    public static readonly TimeSpan MaxAge = TimeSpan.FromMinutes(30);

    private readonly Lock _gate = new();
    private readonly List<ConversationTurn> _turns = [];

    public void Add(string userText, string replyText)
    {
        lock (_gate)
        {
            _turns.Add(new ConversationTurn(userText, replyText, timeProvider.GetUtcNow()));
            if (_turns.Count > MaxTurns)
            {
                _turns.RemoveRange(0, _turns.Count - MaxTurns);
            }
        }
    }

    /// <summary>Los intercambios recientes, del más antiguo al más nuevo.</summary>
    public IReadOnlyList<ConversationTurn> Recent()
    {
        var oldest = timeProvider.GetUtcNow() - MaxAge;
        lock (_gate)
        {
            return _turns.Where(t => t.At >= oldest).ToList();
        }
    }

    public void Clear()
    {
        lock (_gate)
        {
            _turns.Clear();
        }
    }
}
