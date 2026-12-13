using Microsoft.Extensions.Time.Testing;

namespace Nido.Tests.Support;

/// <summary>Reloj controlable con zona horaria fija (UTC−5, sin horario de verano) para pruebas deterministas.</summary>
public static class TestClock
{
    public static readonly TimeZoneInfo Zone =
        TimeZoneInfo.CreateCustomTimeZone("Nido/Test", TimeSpan.FromHours(-5), "Nido Test", "Nido Test");

    /// <summary>13 de diciembre de 2026, 10:00 hora local (15:00 UTC).</summary>
    public static readonly DateTimeOffset DefaultNow = new(2026, 12, 13, 15, 0, 0, TimeSpan.Zero);

    public static FakeTimeProvider Create(DateTimeOffset? now = null)
    {
        var clock = new FakeTimeProvider(now ?? DefaultNow);
        clock.SetLocalTimeZone(Zone);
        return clock;
    }

    /// <summary>Instante correspondiente a una hora local del día indicado (relativo a hoy).</summary>
    public static DateTimeOffset LocalAt(int dayOffset, double hours, DateTimeOffset? now = null)
    {
        var localDate = TimeZoneInfo.ConvertTime(now ?? DefaultNow, Zone).Date.AddDays(dayOffset);
        return new DateTimeOffset(localDate, Zone.BaseUtcOffset).AddHours(hours);
    }
}
