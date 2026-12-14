using System.Globalization;
using Nido.Core.Common;
using Nido.Core.Entities;

namespace Nido.App.ViewModels;

/// <summary>Formatos de fecha y hora en español compartidos por las pantallas.</summary>
internal static class Formatting
{
    public static readonly CultureInfo Spanish = CultureInfo.GetCultureInfo("es");

    public static string Time(DateTimeOffset moment) =>
        moment.ToLocalTime().ToString("HH:mm", Spanish);

    /// <summary>"Hoy 18:00", "Ayer 19:00", "lun 14 dic, 10:00".</summary>
    public static string DayAndTime(DateTimeOffset moment, DateTimeOffset now)
    {
        var local = moment.ToLocalTime();
        var days = (local.Date - now.ToLocalTime().Date).Days;
        var day = days switch
        {
            0 => "Hoy",
            -1 => "Ayer",
            1 => "Mañana",
            _ => local.ToString("ddd d MMM", Spanish),
        };
        return $"{day} {local.ToString("HH:mm", Spanish)}";
    }

    public static string LongDate(DateTimeOffset moment)
    {
        var text = moment.ToLocalTime().ToString("dddd, d 'de' MMMM", Spanish);
        return char.ToUpper(text[0], Spanish) + text[1..];
    }

    /// <summary>"↻ cada lunes" para una tarea que se repite; vacío si no se repite.</summary>
    public static string Repeat(TaskRepeat repeat, DateTimeOffset? dueAt) =>
        repeat == TaskRepeat.None ? string.Empty : $"↻ {TaskRepeatRules.Describe(repeat, dueAt, TimeZoneInfo.Local)}";

    public static Color ParseColor(string hex) => Color.FromArgb(hex);

    public static string Plural(int count, string singular, string plural) =>
        $"{count} {(count == 1 ? singular : plural)}";
}
