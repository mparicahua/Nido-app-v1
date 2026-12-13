using Nido.App.Resources.Styles;

namespace Nido.App.Services;

/// <summary>Tema elegido en Perfil: el del sistema, siempre claro o siempre oscuro.</summary>
public enum ThemePreference
{
    Auto = 0,
    Light = 1,
    Dark = 2,
}

/// <summary>
/// Aplica el tema claro u oscuro: cambia el diccionario de colores (los estilos usan
/// <c>DynamicResource</c>, así que la pantalla se actualiza al momento) y el color de los iconos de
/// la barra de estado. La preferencia se guarda en el teléfono.
/// </summary>
public sealed class ThemeService(IPreferences preferences)
{
    private const string PreferenceKey = "theme";

    private ResourceDictionary? _applied;

    public ThemePreference Preference
    {
        get
        {
            var stored = preferences.Get(PreferenceKey, (int)ThemePreference.Auto);
            return Enum.IsDefined((ThemePreference)stored) ? (ThemePreference)stored : ThemePreference.Auto;
        }
    }

    /// <summary>Si en este momento se ve el tema oscuro.</summary>
    public bool IsDark => _applied is not null
        ? _applied is DarkTheme
        : Application.Current?.RequestedTheme == AppTheme.Dark;

    public void SetPreference(ThemePreference preference)
    {
        preferences.Set(PreferenceKey, (int)preference);
        Apply();
    }

    /// <summary>Aplica la preferencia guardada. Se llama al arrancar y cuando cambia el tema del sistema.</summary>
    public void Apply()
    {
        if (Application.Current is not { } app)
        {
            return;
        }

        app.UserAppTheme = Preference switch
        {
            ThemePreference.Light => AppTheme.Light,
            ThemePreference.Dark => AppTheme.Dark,
            _ => AppTheme.Unspecified,
        };

        var dark = app.RequestedTheme == AppTheme.Dark;
        var wanted = dark ? typeof(DarkTheme) : typeof(LightTheme);
        if (_applied?.GetType() != wanted)
        {
            var merged = app.Resources.MergedDictionaries;
            if (_applied is not null)
            {
                merged.Remove(_applied);
            }

            _applied = dark ? new DarkTheme() : new LightTheme();
            merged.Add(_applied);
        }

#if ANDROID
        Nido.App.Theming.SystemBars.Apply(dark);
#endif
    }
}
