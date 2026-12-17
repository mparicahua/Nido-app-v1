using Android.Content;
using Android.Speech;
using Nido.Core.Abstractions;

namespace Nido.App.Voice;

/// <summary>
/// Reconocimiento de voz con el <see cref="SpeechRecognizer"/> nativo de Android.
/// </summary>
/// <remarks>
/// Se usa la API nativa (y no un paquete de terceros) para obtener resultados parciales y el
/// nivel de la voz (<c>onRmsChanged</c>), que anima el orbe en tiempo real. El reconocedor solo
/// puede crearse y usarse en el hilo principal.
/// </remarks>
public sealed class AndroidSpeechInput : ISpeechInput
{
    /// <summary>Español latinoamericano si el teléfono no está configurado en español.</summary>
    private const string FallbackLanguage = "es-419";

    public bool IsAvailable => SpeechRecognizer.IsRecognitionAvailable(Platform.AppContext);

    public async Task<bool> EnsurePermissionAsync(CancellationToken cancellationToken = default)
    {
        var status = await MainThread.InvokeOnMainThreadAsync(async () =>
        {
            var current = await Permissions.CheckStatusAsync<Permissions.Microphone>();
            return current == PermissionStatus.Granted
                ? current
                : await Permissions.RequestAsync<Permissions.Microphone>();
        });
        return status == PermissionStatus.Granted;
    }

    public async Task<SpeechInputResult> ListenAsync(IProgress<SpeechProgress>? progress, CancellationToken cancellationToken = default)
    {
        cancellationToken.ThrowIfCancellationRequested();

        var completion = new TaskCompletionSource<SpeechInputResult>(TaskCreationOptions.RunContinuationsAsynchronously);

        // El oyente no se libera con Dispose: Android puede llamarlo después de cancelar el
        // reconocedor, y una llamada a un objeto ya liberado cerraba la app. Al terminar se
        // desconecta (Detach) y el recolector lo libera cuando Java lo suelte.
        var listener = new SpeechListener(completion, progress);
        SpeechRecognizer? recognizer = null;

        try
        {
            await MainThread.InvokeOnMainThreadAsync(() =>
            {
                recognizer = SpeechRecognizer.CreateSpeechRecognizer(Platform.AppContext)
                    ?? throw new InvalidOperationException("No se pudo crear el reconocedor de voz.");
                recognizer.SetRecognitionListener(listener);
                recognizer.StartListening(CreateIntent());
            });

            using var registration = cancellationToken.Register(() => completion.TrySetCanceled(cancellationToken));
            return await completion.Task;
        }
        finally
        {
            // También si StartListening falló: el reconocedor ya creado se libera igual.
            listener.Detach();
            if (recognizer is { } created)
            {
                await MainThread.InvokeOnMainThreadAsync(() => Release(created));
            }
        }
    }

    /// <summary>
    /// Cancela y destruye el reconocedor. Un error aquí (el servicio de voz ya se cerró, p. ej. al
    /// salir de la pantalla) no importa: el turno ya terminó y no debe cerrar la app.
    /// </summary>
    private static void Release(SpeechRecognizer recognizer)
    {
        try
        {
            recognizer.Cancel();
            recognizer.Destroy();
        }
        catch (Java.Lang.Exception)
        {
            // El servicio de voz de Android ya no estaba disponible.
        }
        catch (ObjectDisposedException)
        {
            // El reconocedor ya se había liberado.
        }
        finally
        {
            recognizer.Dispose();
        }
    }

    private static Intent CreateIntent()
    {
        var intent = new Intent(RecognizerIntent.ActionRecognizeSpeech);
        intent.PutExtra(RecognizerIntent.ExtraLanguageModel, RecognizerIntent.LanguageModelFreeForm);
        intent.PutExtra(RecognizerIntent.ExtraLanguage, LanguageTag());
        intent.PutExtra(RecognizerIntent.ExtraPartialResults, true);
        intent.PutExtra(RecognizerIntent.ExtraMaxResults, 1);
        intent.PutExtra(RecognizerIntent.ExtraCallingPackage, Platform.AppContext.PackageName);
        return intent;
    }

    /// <summary>El español del teléfono (p. ej. es-PE) o, si no está en español, el latinoamericano.</summary>
    private static string LanguageTag()
    {
        var locale = Java.Util.Locale.Default;
        return locale.Language == "es" ? locale.ToLanguageTag() : FallbackLanguage;
    }
}
