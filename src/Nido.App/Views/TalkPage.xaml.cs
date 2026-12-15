using Microsoft.Extensions.Logging;
using Nido.App.Services;
using Nido.App.ViewModels;

namespace Nido.App.Views;

public partial class TalkPage : ContentPage
{
    private readonly TalkViewModel _viewModel;
    private readonly ThemeService _theme;
    private readonly ILogger<TalkPage> _logger;
    private bool _visible;

    public TalkPage(TalkViewModel viewModel, ThemeService theme, ILogger<TalkPage> logger)
    {
        InitializeComponent();
        BindingContext = _viewModel = viewModel;
        _theme = theme;
        _logger = logger;
    }

    /// <remarks>
    /// <c>async void</c>: un error que escape de aquí cierra la app, así que todo va dentro de un
    /// <c>try</c>. El turno de voz ya informa sus propios errores en pantalla.
    /// </remarks>
    protected override async void OnAppearing()
    {
        base.OnAppearing();
        _visible = true;

        try
        {
            Orb.Resume();

            // La pantalla de voz es siempre oscura: iconos claros en la barra de estado.
#if ANDROID
            Nido.App.Theming.SystemBars.Apply(dark: true);
#endif

            // Se espera a que termine el cambio de pantalla (p. ej. desde Capturar con el teclado
            // abierto) antes de encender el micrófono.
            await Task.Yield();
            if (_visible)
            {
                await _viewModel.StartListeningAsync();
            }
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "No se pudo abrir la pantalla de voz.");
            CrashReport.Save(ex, "La pantalla de voz falló al abrirse");
        }
    }

    protected override void OnDisappearing()
    {
        base.OnDisappearing();
        _visible = false;

        try
        {
            Orb.Pause();
            _viewModel.Cancel();
            _theme.Apply();
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "No se pudo cerrar la pantalla de voz.");
        }
    }
}
