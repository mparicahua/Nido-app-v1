using AndroidX.Core.View;

namespace Nido.App.Theming;

/// <summary>
/// Iconos de la barra de estado y de navegación de Android: oscuros sobre el tema claro y claros
/// sobre el oscuro. La app dibuja de borde a borde, así que el fondo lo pone la página.
/// </summary>
internal static class SystemBars
{
    public static void Apply(bool dark)
    {
        if (Platform.CurrentActivity?.Window is not { } window)
        {
            return;
        }

        if (WindowCompat.GetInsetsController(window, window.DecorView) is not { } controller)
        {
            return;
        }

        controller.AppearanceLightStatusBars = !dark;
        controller.AppearanceLightNavigationBars = !dark;
    }
}
