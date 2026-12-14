using Microsoft.Extensions.Logging;
using Nido.Core.Abstractions;

namespace Nido.App.Services;

/// <summary>
/// Si la Semana muestra los eventos del calendario del teléfono. Apagado hasta que el usuario lo
/// enciende; al encenderlo, Android pide el permiso de leer el calendario (Nido nunca escribe en él).
/// </summary>
public sealed class CalendarAccess(IPreferences preferences, ILogger<CalendarAccess> logger)
{
    private const string EnabledKey = "calendario_activo";

    public bool IsEnabled
    {
        get => preferences.Get(EnabledKey, false);
        private set => preferences.Set(EnabledKey, value);
    }

    /// <summary>Enciende o apaga el calendario. Devuelve si quedó encendido.</summary>
    public async Task<bool> SetEnabledAsync(bool enabled)
    {
        if (!enabled)
        {
            IsEnabled = false;
            return false;
        }

        try
        {
            var status = await MainThread.InvokeOnMainThreadAsync(Permissions.CheckStatusAsync<Permissions.CalendarRead>);
            if (status != PermissionStatus.Granted)
            {
                status = await MainThread.InvokeOnMainThreadAsync(Permissions.RequestAsync<Permissions.CalendarRead>);
            }

            IsEnabled = status == PermissionStatus.Granted;
        }
        catch (Exception ex)
        {
            logger.LogWarning(ex, "No se pudo pedir el permiso del calendario.");
            IsEnabled = false;
        }

        return IsEnabled;
    }
}

/// <summary>Fuera de Android no hay calendario que leer.</summary>
public sealed class NoCalendarReader : ICalendarReader
{
    public Task<IReadOnlyList<CalendarEvent>> GetEventsAsync(DateTimeOffset from, DateTimeOffset to, CancellationToken cancellationToken = default) =>
        Task.FromResult<IReadOnlyList<CalendarEvent>>([]);
}
