using System.Globalization;
using Android.App;
using Android.Content;
using Nido.Core.Abstractions;

namespace Nido.App.Reminders;

/// <summary>
/// Alarmas de Android para los avisos: una por tarea, identificada por su id. Lo programado se guarda
/// en el teléfono para cancelarlo después y para reprogramarlo al reiniciar.
/// </summary>
internal static class ReminderAlarms
{
    private const string PreferencesName = "nido_recordatorios";
    private const string ScheduledKey = "programados";

    private static readonly Lock Gate = new();

    /// <summary>Deja programados exactamente estos avisos.</summary>
    public static void ReplaceAll(Context context, IReadOnlyList<Reminder> reminders)
    {
        lock (Gate)
        {
            if (context.GetSystemService(Context.AlarmService) is not AlarmManager alarms)
            {
                return;
            }

            var wanted = reminders.Select(r => r.TaskId).ToHashSet();
            foreach (var old in Load(context).Where(old => !wanted.Contains(old.TaskId)))
            {
                alarms.Cancel(PendingFor(context, old));
            }

            foreach (var reminder in reminders)
            {
                Schedule(context, alarms, reminder);
            }

            Save(context, reminders);
        }
    }

    /// <summary>Al reiniciar el teléfono Android borra las alarmas: se vuelven a programar las que faltan.</summary>
    public static void RescheduleSaved(Context context)
    {
        var now = DateTimeOffset.UtcNow;
        ReplaceAll(context, [.. Load(context).Where(r => r.At > now)]);
    }

    private static void Schedule(Context context, AlarmManager alarms, Reminder reminder)
    {
        var pending = PendingFor(context, reminder);
        var at = reminder.At.ToUnixTimeMilliseconds();

        // Android 12+ pide un permiso para alarmas exactas; sin él el aviso llega con unos minutos de margen.
        var exact = true;
        if (OperatingSystem.IsAndroidVersionAtLeast(31))
        {
            exact = alarms.CanScheduleExactAlarms();
        }

        if (exact)
        {
            alarms.SetExactAndAllowWhileIdle(AlarmType.RtcWakeup, at, pending);
        }
        else
        {
            alarms.SetAndAllowWhileIdle(AlarmType.RtcWakeup, at, pending);
        }
    }

    private static PendingIntent PendingFor(Context context, Reminder reminder)
    {
        var intent = new Intent(context, typeof(ReminderReceiver));

        // La dirección hace única la alarma de cada tarea, aunque dos ids compartan el código.
        intent.SetData(Android.Net.Uri.Parse($"nido://recordatorio/{reminder.TaskId:N}"));
        intent.PutExtra(ReminderReceiver.ExtraTaskId, reminder.TaskId.ToString("N"));
        intent.PutExtra(ReminderReceiver.ExtraTitle, reminder.Title);
        intent.PutExtra(ReminderReceiver.ExtraList, reminder.ListName);

        return PendingIntent.GetBroadcast(
            context,
            RequestCode(reminder.TaskId),
            intent,
            PendingIntentFlags.UpdateCurrent | PendingIntentFlags.Immutable)!;
    }

    /// <summary>Código estable para una tarea (también identifica su notificación).</summary>
    public static int RequestCode(Guid taskId)
    {
        var bytes = taskId.ToByteArray();
        return BitConverter.ToInt32(bytes, 0) ^ BitConverter.ToInt32(bytes, 4) ^ BitConverter.ToInt32(bytes, 8) ^ BitConverter.ToInt32(bytes, 12);
    }

    // Formato: una línea por aviso, "id \t milisegundos \t título \t lista".
    private static List<Reminder> Load(Context context)
    {
        var text = context.GetSharedPreferences(PreferencesName, FileCreationMode.Private)?.GetString(ScheduledKey, null);
        var reminders = new List<Reminder>();
        foreach (var line in (text ?? string.Empty).Split('\n', StringSplitOptions.RemoveEmptyEntries))
        {
            var parts = line.Split('\t');
            if (parts.Length == 4
                && Guid.TryParseExact(parts[0], "N", out var id)
                && long.TryParse(parts[1], NumberStyles.Integer, CultureInfo.InvariantCulture, out var ms))
            {
                reminders.Add(new Reminder(id, parts[2], DateTimeOffset.FromUnixTimeMilliseconds(ms), parts[3].Length == 0 ? null : parts[3]));
            }
        }

        return reminders;
    }

    private static void Save(Context context, IReadOnlyList<Reminder> reminders)
    {
        var lines = reminders.Select(r => string.Join(
            '\t',
            r.TaskId.ToString("N"),
            r.At.ToUnixTimeMilliseconds().ToString(CultureInfo.InvariantCulture),
            Clean(r.Title),
            Clean(r.ListName)));

        context.GetSharedPreferences(PreferencesName, FileCreationMode.Private)?
            .Edit()?
            .PutString(ScheduledKey, string.Join('\n', lines))?
            .Apply();
    }

    private static string Clean(string? text) => (text ?? string.Empty).Replace('\t', ' ').Replace('\n', ' ').Replace('\r', ' ');
}
