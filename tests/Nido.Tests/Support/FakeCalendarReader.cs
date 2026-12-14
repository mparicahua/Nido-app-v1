using Nido.Core.Abstractions;

namespace Nido.Tests.Support;

/// <summary>Calendario del teléfono de mentira: devuelve los eventos que se le pongan.</summary>
internal sealed class FakeCalendarReader : ICalendarReader
{
    public List<CalendarEvent> Events { get; } = [];

    public int Calls { get; private set; }

    public Task<IReadOnlyList<CalendarEvent>> GetEventsAsync(DateTimeOffset from, DateTimeOffset to, CancellationToken cancellationToken = default)
    {
        Calls++;
        IReadOnlyList<CalendarEvent> result = [.. Events.Where(e => e.End > from && e.Start < to)];
        return Task.FromResult(result);
    }
}
