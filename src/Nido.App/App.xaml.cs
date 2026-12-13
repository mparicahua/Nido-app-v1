using System.Globalization;
using AndroidPlatform = Microsoft.Maui.Controls.PlatformConfiguration.Android;
using AndroidSpecific = Microsoft.Maui.Controls.PlatformConfiguration.AndroidSpecific;

namespace Nido.App;

public partial class App : Application
{
    public App()
    {
        InitializeComponent();

        // Nido es una app en español y con un único tema oscuro.
        var spanish = CultureInfo.GetCultureInfo("es");
        CultureInfo.DefaultThreadCurrentCulture = spanish;
        CultureInfo.DefaultThreadCurrentUICulture = spanish;
        UserAppTheme = AppTheme.Dark;

        // El teclado redimensiona la ventana para que el campo de texto del chat quede visible.
        AndroidSpecific.Application.UseWindowSoftInputModeAdjust(
            this.On<AndroidPlatform>(), AndroidSpecific.WindowSoftInputModeAdjust.Resize);
    }

    protected override Window CreateWindow(IActivationState? activationState) =>
        new(new AppShell()) { Title = "Nido" };
}
