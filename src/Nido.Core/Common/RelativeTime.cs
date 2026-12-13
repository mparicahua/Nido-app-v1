namespace Nido.Core.Common;

/// <summary>Describe una fecha pasada en español natural: "hoy", "ayer", "hace 3 días".</summary>
public static class RelativeTime
{
    public static string Describe(DateTimeOffset moment, DateTimeOffset now, TimeZoneInfo timeZone)
    {
        ArgumentNullException.ThrowIfNull(timeZone);

        var localMoment = TimeZoneInfo.ConvertTime(moment, timeZone).Date;
        var localNow = TimeZoneInfo.ConvertTime(now, timeZone).Date;
        var days = (localNow - localMoment).Days;

        return days switch
        {
            < 0 => "en el futuro",
            0 => "hoy",
            1 => "ayer",
            < 7 => $"hace {days} días",
            < 14 => "hace una semana",
            < 30 => $"hace {days / 7} semanas",
            < 60 => "hace un mes",
            < 365 => $"hace {days / 30} meses",
            _ => days < 730 ? "hace más de un año" : $"hace {days / 365} años",
        };
    }
}
