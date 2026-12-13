using Nido.Core.Abstractions;

namespace Nido.App.Services.Voice;

/// <summary>Plataformas sin reconocimiento de voz implementado: la pantalla lo explica en lugar de fallar.</summary>
public sealed class UnsupportedSpeechInput : ISpeechInput
{
    public bool IsAvailable => false;

    public Task<bool> EnsurePermissionAsync(CancellationToken cancellationToken = default) => Task.FromResult(false);

    public Task<SpeechInputResult> ListenAsync(IProgress<SpeechProgress>? progress, CancellationToken cancellationToken = default) =>
        Task.FromResult(SpeechInputResult.Unavailable);
}
