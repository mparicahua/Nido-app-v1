using Android.App;
using Android.Content.PM;
using Android.OS;

namespace Nido.App;

[Activity(
    Theme = "@style/Maui.SplashTheme",
    MainLauncher = true,
    LaunchMode = LaunchMode.SingleTop,
    ScreenOrientation = ScreenOrientation.Unspecified,
    ConfigurationChanges = ConfigChanges.ScreenSize | ConfigChanges.Orientation | ConfigChanges.UiMode |
                           ConfigChanges.ScreenLayout | ConfigChanges.SmallestScreenSize | ConfigChanges.Density)]
public class MainActivity : MauiAppCompatActivity
{
    /// <summary>Ancho mínimo (en dp) desde el que Android considera tablet la pantalla.</summary>
    private const int TabletSmallestWidthDp = 600;

    protected override void OnCreate(Bundle? savedInstanceState)
    {
        // El teléfono se queda vertical; la tablet gira libremente (horizontal o vertical).
        if ((Resources?.Configuration?.SmallestScreenWidthDp ?? 0) < TabletSmallestWidthDp)
        {
            RequestedOrientation = ScreenOrientation.Portrait;
        }

        base.OnCreate(savedInstanceState);
    }
}
