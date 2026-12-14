using System.Globalization;
using Nido.Core.UseCases.Tasks;

namespace Nido.Core.UseCases.Reminders;

/// <summary>El aviso del resumen de la mañana: un título y una línea con lo del día.</summary>
/// <param name="Title">"Hoy tienes 3 tareas".</param>
/// <param name="Text">"09:00 Pagar el agua · 17:00 Llamar a Ana · y 1 más".</param>
/// <param name="Lines">Una línea por tarea, para la notificación expandida.</param>
public sealed record MorningSummary(string Title, string Text, IReadOnlyList<string> Lines);

/// <summary>
/// Arma el resumen de la mañana con lo de hoy: lo atrasado y lo que vence hoy, con su hora. Se
/// calcula en el momento del aviso, así nunca muestra tareas viejas.
/// </summary>
public sealed class MorningSummaryUseCase(GetTodayUseCase getToday, TimeProvider timeProvider)
{
    /// <summary>Cuántas tareas se nombran en la línea corta.</summary>
    public const int ShownInText = 3;

    private static readonly CultureInfo Spanish = CultureInfo.GetCultureInfo("es");

    public async Task<MorningSummary> ExecuteAsync(CancellationToken cancellationToken = default)
    {
        var today = await getToday.ExecuteAsync(cancellationToken);
        var zone = timeProvider.LocalTimeZone;

        var lines = new List<string>();
        lines.AddRange(today.Overdue.Select(t => $"Atrasada: {t.Title}"));
        lines.AddRange(today.DueToday.Select(t => $"{TimeZoneInfo.ConvertTime(t.DueAt!.Value, zone).ToString("HH:mm", Spanish)} {t.Title}"));

        var count = today.PendingCount;
        if (count == 0)
        {
            var anytime = today.Anytime.Count;
            var text = anytime == 0
                ? "No tienes nada pendiente. Que tengas un buen día."
                : $"Nada con hora. Tienes {Count(anytime, "pendiente sin fecha", "pendientes sin fecha")}.";
            return new MorningSummary("Hoy no tienes nada programado", text, []);
        }

        var title = today.Overdue.Count > 0
            ? $"Hoy tienes {Count(count, "tarea", "tareas")} ({today.Overdue.Count} {(today.Overdue.Count == 1 ? "atrasada" : "atrasadas")})"
            : $"Hoy tienes {Count(count, "tarea", "tareas")}";

        var shown = lines.Take(ShownInText).ToList();
        var rest = lines.Count - shown.Count;
        var line = string.Join(" · ", shown) + (rest > 0 ? $" · y {rest} más" : string.Empty);
        return new MorningSummary(title, line, lines);
    }

    private static string Count(int count, string singular, string plural) =>
        $"{count.ToString(Spanish)} {(count == 1 ? singular : plural)}";
}
