using Android.App;
using Android.Content;
using Android.Content.PM;
using AndroidX.Core.App;
using AndroidX.Core.Content;

namespace Nido.App.Reminders;

/// <summary>Llega a la hora de la tarea y muestra la notificación.</summary>
[BroadcastReceiver(Enabled = true, Exported = false)]
public sealed class ReminderReceiver : BroadcastReceiver
{
    public const string ExtraTaskId = "nido.tarea";
    public const string ExtraTitle = "nido.titulo";
    public const string ExtraList = "nido.lista";

    public const string ChannelId = "recordatorios";

    public override void OnReceive(Context? context, Intent? intent)
    {
        if (context is null || intent?.GetStringExtra(ExtraTitle) is not { } title
            || !Guid.TryParseExact(intent.GetStringExtra(ExtraTaskId), "N", out var taskId))
        {
            return;
        }

        Show(context, taskId, title, intent.GetStringExtra(ExtraList));
    }

    private static void Show(Context context, Guid taskId, string title, string? listName)
    {
        // Android 13+: sin el permiso de notificaciones no se muestra nada.
        if (OperatingSystem.IsAndroidVersionAtLeast(33)
            && ContextCompat.CheckSelfPermission(context, "android.permission.POST_NOTIFICATIONS") != Permission.Granted)
        {
            return;
        }

        EnsureChannel(context);

        var code = ReminderAlarms.RequestCode(taskId);
        var open = context.PackageManager?.GetLaunchIntentForPackage(context.PackageName ?? string.Empty);
        var tap = open is null
            ? null
            : PendingIntent.GetActivity(context, code, open, PendingIntentFlags.UpdateCurrent | PendingIntentFlags.Immutable);

        var text = listName is null ? "Es la hora de esta tarea" : $"Es la hora · {listName}";
        var notification = new NotificationCompat.Builder(context, ChannelId)
            .SetSmallIcon(Resource.Drawable.ic_recordatorio)
            .SetContentTitle(title)
            .SetContentText(text)
            .SetCategory(NotificationCompat.CategoryReminder)
            .SetPriority(NotificationCompat.PriorityHigh)
            .SetColor(unchecked((int)0xFFEF6A3A))
            .SetAutoCancel(true)
            .SetContentIntent(tap)
            .Build();

        NotificationManagerCompat.From(context).Notify(code, notification);
    }

    private static void EnsureChannel(Context context)
    {
        if (!OperatingSystem.IsAndroidVersionAtLeast(26))
        {
            return;
        }

        if (context.GetSystemService(Context.NotificationService) is not NotificationManager manager)
        {
            return;
        }

        var channel = new NotificationChannel(ChannelId, "Recordatorios", NotificationImportance.High)
        {
            Description = "Avisos a la hora de cada tarea",
        };
        manager.CreateNotificationChannel(channel);
    }
}

/// <summary>Al reiniciar el teléfono (o actualizar la app) vuelve a programar los avisos guardados.</summary>
[BroadcastReceiver(Enabled = true, Exported = true)]
[IntentFilter(new[] { Intent.ActionBootCompleted, "android.intent.action.MY_PACKAGE_REPLACED" })]
public sealed class ReminderBootReceiver : BroadcastReceiver
{
    public override void OnReceive(Context? context, Intent? intent)
    {
        if (context is not null)
        {
            ReminderAlarms.RescheduleSaved(context);
        }
    }
}
