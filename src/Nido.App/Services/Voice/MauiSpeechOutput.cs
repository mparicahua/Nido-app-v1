using Microsoft.Extensions.Logging;
using Nido.Core.Abstractions;

namespace Nido.App.Services.Voice;

/// <summary>Síntesis de voz con <see cref="TextToSpeech"/> de MAUI, eligiendo una voz en español.</summary>
public sealed class MauiSpeechOutput(ILogger<MauiSpeechOutput> logger) : ISpeechOutput
{
    /// <summary>Orden de preferencia si no hay voz para el país del teléfono.</summary>
    private static readonly string[] PreferredCountries = ["PE", "US", "MX", "CO", "ES"];

    private Task<Locale?>? _spanishLocale;

    public async Task SpeakAsync(string text, CancellationToken cancellationToken = default)
    {
        if (string.IsNullOrWhiteSpace(text))
        {
            return;
        }

        // Se resuelve una sola vez; si dos llamadas coinciden, ambas obtienen el mismo resultado.
        _spanishLocale ??= FindSpanishLocaleAsync();
        var options = new SpeechOptions { Locale = await _spanishLocale };
        await TextToSpeech.Default.SpeakAsync(text, options, cancellationToken);
    }

    /// <summary>
    /// Voz en español del país del teléfono si existe; si no, la primera preferida disponible.
    /// </summary>
    /// <remarks>
    /// Si el motor no puede listar sus voces, se usa la voz por defecto (<c>null</c>). Sin esto, el
    /// error quedaba guardado en <see cref="_spanishLocale"/> y todas las respuestas en voz alta
    /// fallaban hasta cerrar la app.
    /// </remarks>
    private async Task<Locale?> FindSpanishLocaleAsync()
    {
        try
        {
            return await FindSpanishLocaleCoreAsync();
        }
        catch (Exception ex)
        {
            logger.LogWarning(ex, "No se pudieron listar las voces del motor de síntesis; se usa la voz por defecto.");
            return null;
        }
    }

    private static async Task<Locale?> FindSpanishLocaleCoreAsync()
    {
        var spanish = (await TextToSpeech.Default.GetLocalesAsync())
            .Where(l => string.Equals(l.Language, "es", StringComparison.OrdinalIgnoreCase))
            .ToList();

        return new[] { DeviceCountry() }.Concat(PreferredCountries)
                   .Select(country => spanish.FirstOrDefault(l => string.Equals(l.Country, country, StringComparison.OrdinalIgnoreCase)))
                   .FirstOrDefault(l => l is not null)
               ?? spanish.FirstOrDefault();
    }

    private static string DeviceCountry()
    {
#if ANDROID
        return Java.Util.Locale.Default.Country ?? string.Empty;
#else
        return string.Empty;
#endif
    }
}
