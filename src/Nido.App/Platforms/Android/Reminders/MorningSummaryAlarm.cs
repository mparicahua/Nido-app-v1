using Android.App;
using Android.Content;

namespace Nido.App.Reminders;

/// <summary>
/// Alarma diaria del resumen de la mañana. Se programa solo la próxima; al sonar, el receptor
/// muestra el resumen y programa la del día siguiente. La hora elegida se guarda en el teléfono
/// para reprogramarla al reiniciar.
/// </summary>
internal static class MorningSummaryAlarm
{
    private const string PreferencesName = "nido_resumen";
    private const string EnabledKey = "activo";
    private const string MinutesKey = "minutos";
    private const int RequestCode = 0x4E1D0;

    /// <summary>Id de la notificación del resumen (distinto de los de las tareas).</summary>
    public const int NotificationId = 0x4E1D1;

    public static void Schedule(Context context, bool enabled, int hour, int minute)
    {
        context.GetSharedPreferences(PreferencesName, FileCreationMode.Private)?
            .Edit()?
            .PutBoolean(EnabledKey, enabled)?
            .PutInt(MinutesKey, (hour * 60) + minute)?
            .Apply();

        ScheduleNext(context);
    }

    /// <summary>Programa la próxima alarma con lo guardado (o la cancela si está apagado).</summary>
    public static void ScheduleNext(Context context)
    {
        if (context.GetSystemService(Context.AlarmService) is not AlarmManager alarms)
        {
            return;
        }

        var saved = context.GetSharedPreferences(PreferencesName, FileCreationMode.Private);
        var pending = Pending(context);
        alarms.Cancel(pending);
        if (saved is null || !saved.GetBoolean(EnabledKey, false))
        {
            return;
        }

        var minutes = saved.GetInt(MinutesKey, (7 * 60) + 30);
        var at = NextAt(DateTimeOffset.Now, TimeZoneInfo.Local, minutes / 60, minutes % 60).ToUnixTimeMilliseconds();

        var exact = !OperatingSystem.IsAndroidVersionAtLeast(31) || alarms.CanScheduleExactAlarms();
        if (exact)
        {
            alarms.SetExactAndAllowWhileIdle(AlarmType.RtcWakeup, at, pending);
        }
        else
        {
            alarms.SetAndAllowWhileIdle(AlarmType.RtcWakeup, at, pending);
        }
    }

    /// <summary>La próxima vez que llega esa hora local (hoy si aún no pasó, si no mañana).</summary>
    public static DateTimeOffset NextAt(DateTimeOffset now, TimeZoneInfo zone, int hour, int minute)
    {
        var local = TimeZoneInfo.ConvertTime(now, zone);
        var candidate = local.Date.AddHours(hour).AddMinutes(minute);
        if (candidate <= local.DateTime.AddSeconds(30))
        {
            candidate = candidate.AddDays(1);
        }

        var unspecified = DateTime.SpecifyKind(candidate, DateTimeKind.Unspecified);
        return new DateTimeOffset(unspecified, zone.GetUtcOffset(unspecified));
    }

    private static PendingIntent Pending(Context context)
    {
        var intent = new Intent(context, typeof(MorningSummaryReceiver));
        intent.SetData(Android.Net.Uri.Parse("nido://resumen-manana"));
        return PendingIntent.GetBroadcast(context, RequestCode, intent, PendingIntentFlags.UpdateCurrent | PendingIntentFlags.Immutable)!;
    }
}

/// <summary>Resumen de la mañana con <c>AlarmManager</c> (ver <see cref="MorningSummaryAlarm"/>).</summary>
public sealed class AndroidMorningSummaryScheduler : Nido.App.Services.IMorningSummaryScheduler
{
    public void Schedule(bool enabled, int hour, int minute) =>
        MorningSummaryAlarm.Schedule(Platform.AppContext, enabled, hour, minute);
}
