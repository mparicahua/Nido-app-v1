using System.Globalization;
using Nido.App.Services;
using AndroidPlatform = Microsoft.Maui.Controls.PlatformConfiguration.Android;
using AndroidSpecific = Microsoft.Maui.Controls.PlatformConfiguration.AndroidSpecific;

namespace Nido.App;

public partial class App : Application
{
    private readonly ThemeService _theme;

    public App(ThemeService theme)
    {
        InitializeComponent();
        _theme = theme;

        // Nido es una app en español.
        var spanish = CultureInfo.GetCultureInfo("es");
        CultureInfo.DefaultThreadCurrentCulture = spanish;
        CultureInfo.DefaultThreadCurrentUICulture = spanish;

        // Tema claro u oscuro según Perfil (por defecto, el del sistema).
        _theme.Apply();
        RequestedThemeChanged += (_, _) => _theme.Apply();

        // El teclado redimensiona la ventana para que el campo de texto del chat quede visible.
        AndroidSpecific.Application.UseWindowSoftInputModeAdjust(
            this.On<AndroidPlatform>(), AndroidSpecific.WindowSoftInputModeAdjust.Resize);
    }

    protected override Window CreateWindow(IActivationState? activationState)
    {
        var window = new Window(new AppShell()) { Title = "Nido" };

        // La actividad de Android ya existe: ahora sí se puede ajustar la barra de estado.
        window.Created += (_, _) => _theme.Apply();
        window.Resumed += (_, _) => _theme.Apply();
        return window;
    }
}
