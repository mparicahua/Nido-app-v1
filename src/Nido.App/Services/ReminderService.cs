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
    IPreferences preferences,
    ILogger<ReminderService> logger)
{
    private const string EnabledKey = "avisos_activos";
    private const string AskedKey = "avisos_permiso_pedido";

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
            if (askPermission && scheduled.Count > 0)
            {
                await EnsurePermissionAsync(askAgain: false);
            }
        }
        catch (Exception ex)
        {
            logger.LogWarning(ex, "No se pudieron programar los avisos.");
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
