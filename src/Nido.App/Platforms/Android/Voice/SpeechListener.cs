using Android.OS;
using Android.Speech;
using Nido.Core.Abstractions;

namespace Nido.App.Voice;

/// <summary>Traduce las devoluciones de llamada de <see cref="SpeechRecognizer"/> a resultados de Nido.</summary>
internal sealed class SpeechListener(
    TaskCompletionSource<SpeechInputResult> completion,
    IProgress<SpeechProgress>? progress) : Java.Lang.Object, IRecognitionListener
{
    // Android informa el volumen en dB aproximadamente entre -2 (silencio) y 10 (voz fuerte).
    private const float MinRmsDb = -2f;
    private const float MaxRmsDb = 10f;

    public void OnRmsChanged(float rmsdB)
    {
        var level = Math.Clamp((rmsdB - MinRmsDb) / (MaxRmsDb - MinRmsDb), 0f, 1f);
        progress?.Report(new SpeechProgress(null, level));
    }

    public void OnPartialResults(Bundle? partialResults)
    {
        var text = FirstResult(partialResults);
        if (!string.IsNullOrWhiteSpace(text))
        {
            progress?.Report(new SpeechProgress(text, null));
        }
    }

    public void OnResults(Bundle? results) =>
        completion.TrySetResult(SpeechInputResult.Recognized(FirstResult(results) ?? string.Empty));

    public void OnError(SpeechRecognizerError error) =>
        completion.TrySetResult(error switch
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
