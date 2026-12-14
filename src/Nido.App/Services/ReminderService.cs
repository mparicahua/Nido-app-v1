using Microsoft.Extensions.Logging;
using Nido.Core.UseCases.Reminders;

namespace Nido.App.Services;

/// <summary>
/// Avisos de recordatorio: si están encendidos (Perfil), pide el permiso de notificaciones y
/// mantiene programado un aviso por cada tarea pendiente con hora.
/// </summary>
public sealed class ReminderService(
    AppInitializer initializer,
    SyncRemindersUseCase syncReminders,
    IMorningSummaryScheduler morningSummary,
    IPreferences preferences,
    ILogger<ReminderService> logger)
{
    private const string EnabledKey = "avisos_activos";
    private const string AskedKey = "avisos_permiso_pedido";
    private const string MorningEnabledKey = "resumen_manana_activo";
    private const string MorningTimeKey = "resumen_manana_minutos";

    /// <summary>Hora del resumen de la mañana si el usuario no eligió otra.</summary>
    public static readonly TimeSpan DefaultMorningTime = new(7, 30, 0);

    /// <summary>Resumen de la mañana: encendido por defecto; se apaga o cambia de hora en Perfil.</summary>
    public bool IsMorningSummaryEnabled
    {
        get => preferences.Get(MorningEnabledKey, true);
        set => preferences.Set(MorningEnabledKey, value);
    }

    /// <summary>Hora local del resumen de la mañana.</summary>
    public TimeSpan MorningSummaryTime
    {
        get => TimeSpan.FromMinutes(Math.Clamp(preferences.Get(MorningTimeKey, (int)DefaultMorningTime.TotalMinutes), 0, (24 * 60) - 1));
        set => preferences.Set(MorningTimeKey, (int)value.TotalMinutes);
    }

    /// <summary>Encendidos por defecto; se apagan en Perfil.</summary>
    public bool IsEnabled
    {
        get => preferences.Get(EnabledKey, true);
        set => preferences.Set(EnabledKey, value);
    }

    /// <summary>Reprograma los avisos. Nunca lanza: un aviso que falla no debe romper la pantalla.</summary>
    /// <param name="askPermission">
    /// Si hay avisos y Android aún no da permiso de notificaciones, lo pide (una sola vez: si el
    /// usuario dice que no, se respeta y se puede cambiar desde Perfil).
    /// </param>
    public async Task SyncAsync(bool askPermission = false)
    {
        try
        {
            await initializer.EnsureInitializedAsync();
            var scheduled = await syncReminders.ExecuteAsync(IsEnabled);
            ScheduleMorningSummary();
            if (askPermission && (scheduled.Count > 0 || IsMorningSummaryEnabled))
            {
                await EnsurePermissionAsync(askAgain: false);
            }
        }
        catch (Exception ex)
        {
            logger.LogWarning(ex, "No se pudieron programar los avisos.");
        }
    }

    /// <summary>Programa (o cancela) el resumen diario según lo elegido en Perfil. Nunca lanza.</summary>
    public void ScheduleMorningSummary()
    {
        try
        {
            var time = MorningSummaryTime;
            morningSummary.Schedule(IsMorningSummaryEnabled, time.Hours, time.Minutes);
        }
        catch (Exception ex)
        {
            logger.LogWarning(ex, "No se pudo programar el resumen de la mañana.");
        }
    }

    /// <summary>Si Android permite mostrar notificaciones; si no, lo pide.</summary>
    /// <param name="askAgain">Pedirlo aunque ya se haya pedido antes (el usuario encendió los avisos).</param>
    public async Task<bool> EnsurePermissionAsync(bool askAgain)
    {
        try
        {
            var status = await Permissions.CheckStatusAsync<Permissions.PostNotifications>();
            if (status == PermissionStatus.Granted)
            {
                return true;
            }

            if (!askAgain && preferences.Get(AskedKey, false))
            {
                return false;
            }

            preferences.Set(AskedKey, true);
            status = await MainThread.InvokeOnMainThreadAsync(Permissions.RequestAsync<Permissions.PostNotifications>);
            return status == PermissionStatus.Granted;
        }
        catch (Exception ex)
        {
            logger.LogWarning(ex, "No se pudo pedir el permiso de notificaciones.");
            return false;
        }
    }
}

/// <summary>Fuera de Android no hay avisos (la app solo se publica para Android).</summary>
public sealed class NoReminderScheduler : Nido.Core.Abstractions.IReminderScheduler
{
    public Task ReplaceAllAsync(IReadOnlyList<Nido.Core.Abstractions.Reminder> reminders, CancellationToken cancellationToken = default) =>
        Task.CompletedTask;
}

/// <summary>Programa el aviso diario del resumen de la mañana (en Android, con <c>AlarmManager</c>).</summary>
public interface IMorningSummaryScheduler
{
    /// <summary>Deja programado el próximo resumen a esa hora local, o lo cancela si está apagado.</summary>
    void Schedule(bool enabled, int hour, int minute);
}

/// <summary>Fuera de Android no hay resumen de la mañana.</summary>
public sealed class NoMorningSummaryScheduler : IMorningSummaryScheduler
{
    public void Schedule(bool enabled, int hour, int minute)
    {
    }
}
