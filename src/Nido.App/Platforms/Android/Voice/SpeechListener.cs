using Android.OS;
using Android.Runtime;
using Android.Speech;
using Nido.Core.Abstractions;

namespace Nido.App.Voice;

/// <summary>Traduce las devoluciones de llamada de <see cref="SpeechRecognizer"/> a resultados de Nido.</summary>
/// <remarks>
/// Android puede seguir llamando al oyente un momento después de cancelar el reconocedor (p. ej.
/// <c>onError</c> al tocar ✓ o ✕ mientras Nido escucha). Por eso el oyente nunca se libera a mano y,
/// si .NET tuviera que recrearlo desde Java, tiene el constructor que eso pide: sin él, la app se
/// cerraba con "Unable to activate instance of type SpeechListener from native handle". Una vez
/// terminado el turno (<see cref="Detach"/>), las llamadas que lleguen tarde se ignoran.
/// </remarks>
internal sealed class SpeechListener : Java.Lang.Object, IRecognitionListener
{
    // Android informa el volumen en dB aproximadamente entre -2 (silencio) y 10 (voz fuerte).
    private const float MinRmsDb = -2f;
    private const float MaxRmsDb = 10f;

    private TaskCompletionSource<SpeechInputResult>? _completion;
    private IProgress<SpeechProgress>? _progress;

    public SpeechListener(TaskCompletionSource<SpeechInputResult> completion, IProgress<SpeechProgress>? progress)
    {
        _completion = completion;
        _progress = progress;
    }

    /// <summary>Lo usa .NET si Java llama a un oyente cuyo objeto .NET ya no existe: queda inerte.</summary>
    internal SpeechListener(IntPtr handle, JniHandleOwnership transfer)
        : base(handle, transfer)
    {
    }

    /// <summary>El turno terminó: lo que Android avise después ya no le importa a nadie.</summary>
    public void Detach()
    {
        _completion = null;
        _progress = null;
    }

    public void OnRmsChanged(float rmsdB)
    {
        var level = Math.Clamp((rmsdB - MinRmsDb) / (MaxRmsDb - MinRmsDb), 0f, 1f);
        _progress?.Report(new SpeechProgress(null, level));
    }

    public void OnPartialResults(Bundle? partialResults)
    {
        var text = FirstResult(partialResults);
        if (!string.IsNullOrWhiteSpace(text))
        {
            _progress?.Report(new SpeechProgress(text, null));
        }
    }

    public void OnResults(Bundle? results) =>
        _completion?.TrySetResult(SpeechInputResult.Recognized(FirstResult(results) ?? string.Empty));

    public void OnError(SpeechRecognizerError error) =>
        _completion?.TrySetResult(error switch
        {
            SpeechRecognizerError.NoMatch or SpeechRecognizerError.SpeechTimeout => SpeechInputResult.NotUnderstood,
            SpeechRecognizerError.InsufficientPermissions => SpeechInputResult.PermissionDenied,
            _ when OperatingSystem.IsAndroidVersionAtLeast(31) && IsLanguageProblem(error) => SpeechInputResult.Unavailable,
            _ => SpeechInputResult.Failed,
        });

    public void OnReadyForSpeech(Bundle? @params)
    {
    }

    public void OnBeginningOfSpeech()
    {
    }

    public void OnBufferReceived(byte[]? buffer)
    {
    }

    public void OnEndOfSpeech()
    {
    }

    public void OnEvent(int eventType, Bundle? @params)
    {
    }

    /// <summary>Errores de idioma (Android 12+): el reconocedor no tiene español instalado.</summary>
    [System.Runtime.Versioning.SupportedOSPlatform("android31.0")]
    private static bool IsLanguageProblem(SpeechRecognizerError error) =>
        error is SpeechRecognizerError.LanguageNotSupported or SpeechRecognizerError.LanguageUnavailable;

    private static string? FirstResult(Bundle? bundle) =>
        bundle?.GetStringArrayList(SpeechRecognizer.ResultsRecognition)?.FirstOrDefault();
}
