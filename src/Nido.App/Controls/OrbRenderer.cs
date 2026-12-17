using SkiaSharp;

namespace Nido.App.Controls;

/// <summary>
/// Dibuja el orbe de Nido. No depende de MAUI: solo de SkiaSharp, así se puede reutilizar
/// (vista animada, capturas, pruebas) y razonar sobre él de forma aislada.
/// </summary>
/// <remarks>
/// El contorno es un círculo deformado por la suma de tres ondas senoidales que se desplazan en el
/// tiempo; cada <see cref="OrbState"/> define amplitud, velocidad, respiración y brillo. Los
/// parámetros se interpolan cuadro a cuadro para que los cambios de estado sean suaves, y las fases
/// se integran (velocidad × dt) para que cambiar de velocidad no provoque saltos.
/// </remarks>
public sealed class OrbRenderer
{
    private const int ContourPoints = 120;

    private static readonly SKColor[] CoreColors =
    [
        SKColor.Parse("#FFE0CC"),
        SKColor.Parse("#F2703F"),
        SKColor.Parse("#6A4BE0"),
        SKColor.Parse("#2B2350"),
    ];

    private static readonly float[] CoreStops = [0f, 0.4f, 0.82f, 1f];

    private OrbParameters _current = OrbParameters.For(OrbState.Idle);
    /// <summary>Medio lado mínimo del lienzo (en píxeles) para dibujar el orbe.</summary>
    private const float MinHalfSize = 8f;

    private double _lastSeconds = double.NaN;
    private float _wobblePhase;
    private float _breathPhase;

    /// <summary>Dibuja un cuadro.</summary>
    /// <param name="elapsedSeconds">Tiempo total de animación; debe ser creciente.</param>
    /// <param name="level">Nivel de audio entre 0 y 1.</param>
    public void Render(SKCanvas canvas, SKImageInfo info, OrbState state, float level, double elapsedSeconds)
    {
        ArgumentNullException.ThrowIfNull(canvas);

        var dt = double.IsNaN(_lastSeconds) ? 0f : (float)Math.Clamp(elapsedSeconds - _lastSeconds, 0, 0.1);
        _lastSeconds = elapsedSeconds;

        _current = OrbParameters.Lerp(_current, OrbParameters.For(state), Math.Clamp(dt * 3.6f, 0f, 1f));
        var p = _current;
        level = Math.Clamp(level, 0f, 1f);
        _wobblePhase += dt * p.Speed;
        _breathPhase += dt * p.BreathSpeed;

        canvas.Clear(SKColors.Transparent);

        var center = new SKPoint(info.Width / 2f, info.Height / 2f);
        var halfSize = Math.Min(info.Width, info.Height) / 2f;

        // Con el lienzo casi sin tamaño (p. ej. con el teclado abierto) no hay orbe que dibujar, y
        // los degradados y desenfoques de radio cero no son válidos.
        if (halfSize < MinHalfSize)
        {
            return;
        }
        var baseRadius = halfSize * 0.54f;
        var radius = baseRadius * (1f + (0.025f * MathF.Sin(_breathPhase)) + (0.08f * level));

        // El halo nunca supera el lienzo: así no se ve el borde recortado de la vista.
        DrawGlow(canvas, center, Math.Min(radius * 1.8f, halfSize), p);
        DrawBlob(canvas, center, radius, _wobblePhase, p, level);
        DrawHighlight(canvas, center, radius);

        if (p.RingOpacity > 0.01f)
        {
            DrawThinkingRing(canvas, center, radius, (float)elapsedSeconds, p.RingOpacity);
        }
    }

    /// <summary>Salta la interpolación y aplica de inmediato los parámetros del estado.</summary>
    public void SnapTo(OrbState state) => _current = OrbParameters.For(state);

    private static void DrawGlow(SKCanvas canvas, SKPoint center, float glowRadius, OrbParameters p)
    {
        using var shader = SKShader.CreateRadialGradient(
            center,
            glowRadius,
            [CoreColors[1].WithAlpha((byte)(110 * p.Glow)), CoreColors[2].WithAlpha((byte)(40 * p.Glow)), SKColors.Transparent],
            [0f, 0.55f, 1f],
            SKShaderTileMode.Clamp);
        using var paint = new SKPaint { Shader = shader, IsAntialias = true };
        canvas.DrawCircle(center, glowRadius, paint);
    }

    private static void DrawBlob(SKCanvas canvas, SKPoint center, float radius, float phase, OrbParameters p, float level)
    {
        // Capa trasera: más grande, desplazada en fase y teñida de violeta para dar profundidad.
        using (var back = BuildContour(center, radius * 1.04f, (phase * 0.8f) + 2.1f, (p.Amplitude * 1.3f) + (level * 0.05f)))
        using (var backPaint = new SKPaint
        {
            IsAntialias = true,
            Color = CoreColors[3].WithAlpha(90),
            MaskFilter = SKMaskFilter.CreateBlur(SKBlurStyle.Normal, radius * 0.06f),
        })
        {
            canvas.DrawPath(back, backPaint);
        }

        // Núcleo: degradado radial con el foco arriba a la izquierda.
        using var path = BuildContour(center, radius, phase, p.Amplitude + (level * 0.06f));
        var focus = new SKPoint(center.X - (radius * 0.35f), center.Y - (radius * 0.4f));
        using var shader = SKShader.CreateTwoPointConicalGradient(
            focus,
            radius * 0.05f,
            center,
            radius * 1.25f,
            CoreColors,
            CoreStops,
            SKShaderTileMode.Clamp);
        using var paint = new SKPaint { Shader = shader, IsAntialias = true };
        canvas.DrawPath(path, paint);
    }

    private static void DrawHighlight(SKCanvas canvas, SKPoint center, float radius)
    {
        using var paint = new SKPaint
        {
            IsAntialias = true,
            Color = SKColors.White.WithAlpha(60),
            MaskFilter = SKMaskFilter.CreateBlur(SKBlurStyle.Normal, radius * 0.12f),
        };
        var rect = SKRect.Create(center.X - (radius * 0.62f), center.Y - (radius * 0.7f), radius * 0.7f, radius * 0.42f);
        canvas.DrawOval(rect, paint);
    }

    private static void DrawThinkingRing(SKCanvas canvas, SKPoint center, float radius, float t, float opacity)
    {
        using var paint = new SKPaint
        {
            IsAntialias = true,
            Style = SKPaintStyle.Stroke,
            StrokeWidth = radius * 0.035f,
            StrokeCap = SKStrokeCap.Round,
            Color = CoreColors[0].WithAlpha((byte)(200 * opacity)),
        };
        var ringRadius = radius * 1.28f;
        var bounds = new SKRect(center.X - ringRadius, center.Y - ringRadius, center.X + ringRadius, center.Y + ringRadius);
        var start = (t * 220f) % 360f;
        var sweep = 70f + (50f * MathF.Sin(t * 2.2f));
        using var builder = new SKPathBuilder();
        builder.AddArc(bounds, start, sweep);
        using var arc = builder.Detach();
        canvas.DrawPath(arc, paint);
    }

    /// <summary>Contorno orgánico: radio modulado por tres armónicos que viajan a distinta velocidad.</summary>
    private static SKPath BuildContour(SKPoint center, float radius, float phase, float amplitude)
    {
        using var builder = new SKPathBuilder();
        for (var i = 0; i <= ContourPoints; i++)
        {
            var angle = i * MathF.Tau / ContourPoints;
            var wobble =
                (0.55f * MathF.Sin((3 * angle) + (phase * 1.3f))) +
                (0.30f * MathF.Sin((5 * angle) - (phase * 1.7f))) +
                (0.15f * MathF.Sin((2 * angle) + (phase * 0.6f)));
            var r = radius * (1f + (amplitude * wobble));
            var point = new SKPoint(center.X + (r * MathF.Cos(angle)), center.Y + (r * MathF.Sin(angle)));

            if (i == 0)
            {
                builder.MoveTo(point);
            }
            else
            {
                builder.LineTo(point);
            }
        }

        builder.Close();
        return builder.Detach();
    }

    /// <summary>Parámetros de animación de cada estado.</summary>
    private readonly record struct OrbParameters(float Amplitude, float Speed, float BreathSpeed, float Glow, float RingOpacity)
    {
        public static OrbParameters For(OrbState state) => state switch
        {
            OrbState.Listening => new(0.075f, 1.8f, 3.2f, 1.0f, 0f),
            OrbState.Thinking => new(0.035f, 2.6f, 1.4f, 0.7f, 1f),
            OrbState.Speaking => new(0.06f, 1.4f, 5.5f, 0.9f, 0f),
            _ => new(0.018f, 0.6f, 1.2f, 0.55f, 0f),
        };

        public static OrbParameters Lerp(OrbParameters a, OrbParameters b, float k) => new(
            a.Amplitude + ((b.Amplitude - a.Amplitude) * k),
            a.Speed + ((b.Speed - a.Speed) * k),
            a.BreathSpeed + ((b.BreathSpeed - a.BreathSpeed) * k),
            a.Glow + ((b.Glow - a.Glow) * k),
            a.RingOpacity + ((b.RingOpacity - a.RingOpacity) * k));
    }
}
