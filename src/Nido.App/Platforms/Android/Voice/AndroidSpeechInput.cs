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
        using var listener = new SpeechListener(completion, progress);
        SpeechRecognizer? recognizer = null;

        await MainThread.InvokeOnMainThreadAsync(() =>
        {
            recognizer = SpeechRecognizer.CreateSpeechRecognizer(Platform.AppContext)
                ?? throw new InvalidOperationException("No se pudo crear el reconocedor de voz.");
            recognizer.SetRecognitionListener(listener);
            recognizer.StartListening(CreateIntent());
        });

        try
        {
            using var registration = cancellationToken.Register(() => completion.TrySetCanceled(cancellationToken));
            return await completion.Task;
        }
        finally
        {
            await MainThread.InvokeOnMainThreadAsync(() =>
            {
                recognizer?.Cancel();
                recognizer?.Destroy();
            });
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
