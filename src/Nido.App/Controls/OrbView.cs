using System.Diagnostics;
using SkiaSharp.Views.Maui;
using SkiaSharp.Views.Maui.Controls;

namespace Nido.App.Controls;

/// <summary>
/// Orbe animado de la pantalla de voz: un <see cref="SKCanvasView"/> que redibuja a ~60 fps
/// mientras está en pantalla. El dibujo vive en <see cref="OrbRenderer"/>.
/// </summary>
/// <remarks>
/// La página de voz sigue viva cuando se va a otra pestaña, así que la página pausa el orbe al
/// salir (<see cref="Pause"/>) y lo reanuda al volver (<see cref="Resume"/>). Un error al dibujar
/// detiene la animación en vez de cerrar la app.
/// </remarks>
public sealed class OrbView : SKCanvasView
{
    public static readonly BindableProperty StateProperty = BindableProperty.Create(
        nameof(State), typeof(OrbState), typeof(OrbView), OrbState.Idle);

    /// <summary>Nivel de entrada de audio [0, 1]. En la fase 0 se simula.</summary>
    public static readonly BindableProperty LevelProperty = BindableProperty.Create(
        nameof(Level), typeof(double), typeof(OrbView), 0d);

    private static readonly TimeSpan FrameInterval = TimeSpan.FromMilliseconds(16);

    private readonly OrbRenderer _renderer = new();
    private readonly Stopwatch _clock = new();
    private IDispatcherTimer? _timer;
    private bool _paused;

    public OrbState State
    {
        get => (OrbState)GetValue(StateProperty);
        set => SetValue(StateProperty, value);
    }

    public double Level
    {
        get => (double)GetValue(LevelProperty);
        set => SetValue(LevelProperty, value);
    }

    protected override void OnHandlerChanged()
    {
        base.OnHandlerChanged();

        if (Handler is null)
        {
            StopAnimation();
        }
        else if (!_paused)
        {
            StartAnimation();
        }
    }

    /// <summary>Detiene la animación mientras la pantalla de voz no se ve.</summary>
    public void Pause()
    {
        _paused = true;
        StopAnimation();
    }

    /// <summary>Reanuda la animación al volver a la pantalla de voz.</summary>
    public void Resume()
    {
        _paused = false;
        if (Handler is not null)
        {
            StartAnimation();
        }
    }

    protected override void OnPaintSurface(SKPaintSurfaceEventArgs e)
    {
        base.OnPaintSurface(e);
        try
        {
            _renderer.Render(e.Surface.Canvas, e.Info, State, (float)Level, _clock.Elapsed.TotalSeconds);
        }
        catch (Exception ex)
        {
            // Dibujar ocurre en una llamada de Android: un error aquí cerraría la app.
            StopAnimation();
            Services.CrashReport.Save(ex, "El orbe dejó de animarse");
        }
    }

    private void StartAnimation()
    {
        if (_timer is not null)
        {
            return;
        }

        _clock.Start();
        _timer = Dispatcher.CreateTimer();
        _timer.Interval = FrameInterval;
        _timer.Tick += OnTick;
        _timer.Start();
    }

    private void StopAnimation()
    {
        if (_timer is null)
        {
            return;
        }

        _timer.Stop();
        _timer.Tick -= OnTick;
        _timer = null;
        _clock.Stop();
    }

    private void OnTick(object? sender, EventArgs e)
    {
        try
        {
            InvalidateSurface();
        }
        catch (ObjectDisposedException)
        {
            // Android ya liberó la vista nativa (p. ej. al cambiar de pestaña): no hay qué redibujar.
            StopAnimation();
        }
    }
}
