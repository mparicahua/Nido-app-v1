namespace Nido.Core.Common;

/// <summary>
/// Extrae el objeto de una pregunta sobre el historial: "¿Ya compré aceite?" → "aceite".
/// </summary>
/// <remarks>
/// Es una heurística deliberadamente simple para la fase 0. Cuando llegue la integración con
/// Gemini, el modelo devolverá la intención y el término estructurados y esta clase quedará
/// como respaldo sin conexión.
/// </remarks>
public static class QuestionTermExtractor
{
    private static readonly HashSet<string> StopWords = new(StringComparer.Ordinal)
    {
        // Partículas y artículos
        "ya", "he", "ha", "hemos", "el", "la", "los", "las", "un", "una", "unos", "unas",
        "de", "del", "al", "a", "que", "si", "me", "mi", "mis", "lo", "le", "se", "por", "para",
        "cuando", "fue", "vez", "ultima", "ultimo", "alguna", "nido", "oye", "hola",
        // Verbos frecuentes en preguntas de historial (ya normalizados, sin tildes)
        "compre", "comprado", "compramos", "pague", "pagado", "pagamos", "hice", "hecho", "hicimos",
        "llame", "llamado", "regue", "regado", "saque", "sacado", "limpie", "limpiado",
        "lave", "lavado", "termine", "terminado", "recogi", "recogido", "tome", "tomado",
        // Preguntas sobre recuerdos ("¿dónde dejé las llaves?")
        "donde", "deje", "dejamos", "puse", "guarde", "esta", "estan", "es", "son", "cual",
    };

    public static string Extract(string question)
    {
        var normalized = TextNormalizer.Normalize(question);
        var cleaned = new string(normalized.Select(c => char.IsLetterOrDigit(c) ? c : ' ').ToArray());
        var words = cleaned
            .Split(' ', StringSplitOptions.RemoveEmptyEntries)
            .Where(word => !StopWords.Contains(word));

        return string.Join(' ', words);
    }
}
