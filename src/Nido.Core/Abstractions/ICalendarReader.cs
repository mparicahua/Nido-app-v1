namespace Nido.Core.Abstractions;

/// <summary>Un evento del calendario del teléfono (Google Calendar u otro), solo para leer.</summary>
/// <param name="Title">Título del evento.</param>
/// <param name="Start">Inicio.</param>
/// <param name="End">Fin.</param>
/// <param name="AllDay">Evento de todo el día: se muestra, pero no ocupa horas.</param>
public sealed record CalendarEvent(string Title, DateTimeOffset Start, DateTimeOffset End, bool AllDay = false);

/// <summary>
/// Lee los eventos del calendario del teléfono. Nido nunca escribe en él. Si el usuario no dio
/// permiso, devuelve una lista vacía.
/// </summary>
public interface ICalendarReader
{
    /// <summary>Eventos que se cruzan con el intervalo [from, to), ordenados por inicio.</summary>
    Task<IReadOnlyList<CalendarEvent>> GetEventsAsync(DateTimeOffset from, DateTimeOffset to, CancellationToken cancellationToken = default);
}
