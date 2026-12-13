namespace Nido.Core.Abstractions;

public enum SpeechInputOutcome
{
    /// <summary>Se reconoció una frase.</summary>
    Recognized = 0,

    /// <summary>Hubo silencio o no se entendió lo que se dijo.</summary>
    NotUnderstood = 1,

    /// <summary>El usuario no concedió el permiso del micrófono.</summary>
    PermissionDenied = 2,

    /// <summary>El dispositivo no ofrece reconocimiento de voz (o no para este idioma).</summary>
    Unavailable = 3,

    /// <summary>Otro error del reconocedor (red, audio, servicio ocupado…).</summary>
    Failed = 4,
}

/// <summary>Resultado de escuchar una frase.</summary>
public sealed record SpeechInputResult(SpeechInputOutcome Outcome, string Text = "")
{
    public static SpeechInputResult NotUnderstood { get; } = new(SpeechInputOutcome.NotUnderstood);

    public static SpeechInputResult PermissionDenied { get; } = new(SpeechInputOutcome.PermissionDenied);

    public static SpeechInputResult Unavailable { get; } = new(SpeechInputOutcome.Unavailable);

    public static SpeechInputResult Failed { get; } = new(SpeechInputOutcome.Failed);

    public static SpeechInputResult Recognized(string text) =>
        string.IsNullOrWhiteSpace(text) ? NotUnderstood : new(SpeechInputOutcome.Recognized, text.Trim());
}

/// <summary>Avance mientras se escucha: texto parcial reconocido y/o nivel de la voz.</summary>
/// <param name="PartialText">Lo reconocido hasta ahora, si el reconocedor lo informa.</param>
/// <param name="Level">Volumen de la voz normalizado entre 0 y 1, si se informa.</param>
public sealed record SpeechProgress(string? PartialText, double? Level);

/// <summary>
/// Reconocimiento de voz del dispositivo (Speech-to-Text). La implementación vive en la app,
/// porque depende de la plataforma (en Android, <c>SpeechRecognizer</c>).
/// </summary>
public interface ISpeechInput
{
    /// <summary>Indica si el dispositivo tiene un servicio de reconocimiento de voz.</summary>
    bool IsAvailable { get; }

    /// <summary>Comprueba el permiso del micrófono y, si falta, lo pide al usuario.</summary>
    Task<bool> EnsurePermissionAsync(CancellationToken cancellationToken = default);

    /// <summary>Escucha una frase y termina cuando el usuario deja de hablar.</summary>
    Task<SpeechInputResult> ListenAsync(IProgress<SpeechProgress>? progress, CancellationToken cancellationToken = default);
}
