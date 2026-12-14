using Android.App;
using Android.Content;
using Android.Content.PM;
using AndroidX.Core.App;
using AndroidX.Core.Content;
using Microsoft.Extensions.Logging;
using Nido.App.Services;
using Nido.Core.UseCases.Reminders;

namespace Nido.App.Reminders;

/// <summary>
/// Llega a la hora del resumen: lee las tareas de hoy, muestra la notificación y programa la del
/// día siguiente.
/// </summary>
[BroadcastReceiver(Enabled = true, Exported = false)]
public sealed class MorningSummaryReceiver : BroadcastReceiver
{
    public const string ChannelId = "resumen_manana";

    public override void OnReceive(Context? context, Intent? intent)
    {
        if (context is null)
        {
            return;
        }

        // Leer la base toma un momento: Android da unos segundos con GoAsync.
        var pending = GoAsync();
        _ = Task.Run(async () =>
        {
            try
            {
                var summary = await BuildAsync();
                Show(context, summary);
            }
            finally
            {
                MorningSummaryAlarm.ScheduleNext(context);
                pending?.Finish();
            }
        });
    }

    private static async Task<MorningSummary> BuildAsync()
    {
        var services = IPlatformApplication.Current?.Services;
        try
        {
            if (services?.GetService(typeof(AppInitializer)) is AppInitializer initializer
                && services.GetService(typeof(MorningSummaryUseCase)) is MorningSummaryUseCase useCase)
            {
                await initializer.EnsureInitializedAsync();
                using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(8));
                return await useCase.ExecuteAsync(timeout.Token);
            }
        }
        catch (Exception ex)
        {
            (services?.GetService(typeof(ILogger<MorningSummaryReceiver>)) as ILogger)?.LogWarning(ex, "No se pudo armar el resumen de la mañana.");
        }

        return new MorningSummary("Buenos días", "Abre Nido para ver lo que tienes hoy.", []);
    }

    private static void Show(Context context, MorningSummary summary)
    {
        if (OperatingSystem.IsAndroidVersionAtLeast(33)
            && ContextCompat.CheckSelfPermission(context, "android.permission.POST_NOTIFICATIONS") != Permission.Granted)
        {
            return;
        }

        EnsureChannel(context);

        var open = context.PackageManager?.GetLaunchIntentForPackage(context.PackageName ?? string.Empty);
        var tap = open is null
            ? null
            : PendingIntent.GetActivity(context, MorningSummaryAlarm.NotificationId, open, PendingIntentFlags.UpdateCurrent | PendingIntentFlags.Immutable);

        var builder = new NotificationCompat.Builder(context, ChannelId);
        builder.SetSmallIcon(Resource.Drawable.ic_recordatorio);
        builder.SetContentTitle(summary.Title);
        builder.SetContentText(summary.Text);
        builder.SetCategory(NotificationCompat.CategoryReminder);
        builder.SetPriority(NotificationCompat.PriorityDefault);
        builder.SetColor(unchecked((int)0xFFEF6A3A));
        builder.SetAutoCancel(true);
        builder.SetContentIntent(tap);

        if (summary.Lines.Count > 0)
        {
            var inbox = new NotificationCompat.InboxStyle();
            inbox.SetBigContentTitle(summary.Title);
            foreach (var line in summary.Lines.Take(6))
            {
                inbox.AddLine(line);
            }

            if (summary.Lines.Count > 6)
            {
                inbox.SetSummaryText($"y {summary.Lines.Count - 6} más");
            }

            builder.SetStyle(inbox);
        }

        if (builder.Build() is { } notification)
        {
            NotificationManagerCompat.From(context)?.Notify(MorningSummaryAlarm.NotificationId, notification);
        }
    }

    private static void EnsureChannel(Context context)
    {
        if (!OperatingSystem.IsAndroidVersionAtLeast(26)
            || context.GetSystemService(Context.NotificationService) is not NotificationManager manager)
        {
            return;
        }

        manager.CreateNotificationChannel(new NotificationChannel(ChannelId, "Resumen de la mañana", NotificationImportance.Default)
        {
            Description = "Lo que tienes hoy, a la hora que elijas",
        });
    }
}
