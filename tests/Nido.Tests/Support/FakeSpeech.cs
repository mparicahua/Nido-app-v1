using Nido.Core.Abstractions;

namespace Nido.Tests.Support;

/// <summary>Reconocedor de voz falso: devuelve un resultado preparado y emite avances simulados.</summary>
internal sealed class FakeSpeechInput : ISpeechInput
{
    public bool IsAvailable { get; set; } = true;

    public bool PermissionGranted { get; set; } = true;

    public SpeechInputResult NextResult { get; set; } = SpeechInputResult.Recognized("¿Ya compré aceite?");

    public IReadOnlyList<SpeechProgress> ProgressToEmit { get; set; } = [];

    public int ListenCalls { get; private set; }

    /// <summary>Si se asigna, ListenAsync espera a que se cancele (simula al usuario hablando).</summary>
    public bool WaitForCancellation { get; set; }

    public Task<bool> EnsurePermissionAsync(CancellationToken cancellationToken = default) => Task.FromResult(PermissionGranted);

    public async Task<SpeechInputResult> ListenAsync(IProgress<SpeechProgress>? progress, CancellationToken cancellationToken = default)
    {
        ListenCalls++;
        foreach (var p in ProgressToEmit)
        {
            progress?.Report(p);
        }

        if (WaitForCancellation)
        {
            await Task.Delay(Timeout.Infinite, cancellationToken);
        }

        return NextResult;
    }
}

/// <summary>Sintetizador falso: registra lo que se habría dicho.</summary>
internal sealed class FakeSpeechOutput : ISpeechOutput
{
    public List<string> Spoken { get; } = [];

    /// <summary>Si se asigna, SpeakAsync lanza este error (simula un motor de síntesis que falla).</summary>
    public Exception? FailWith { get; set; }

    public Task SpeakAsync(string text, CancellationToken cancellationToken = default)
    {
        cancellationToken.ThrowIfCancellationRequested();
        if (FailWith is not null)
        {
            throw FailWith;
        }

        Spoken.Add(text);
        return Task.CompletedTask;
    }
}

/// <summary>Asistente falso con respuesta fija que recuerda el canal recibido.</summary>
internal sealed class FakeAssistant : IAssistant
{
    public List<(string Message, Nido.Core.Entities.EntitySource Source)> Received { get; } = [];

    public TaskProposal? NextProposal { get; set; }

    public Task<AssistantReply> ReplyAsync(string message, Nido.Core.Entities.EntitySource source = Nido.Core.Entities.EntitySource.Assistant, CancellationToken cancellationToken = default)
    {
        Received.Add((message, source));
        return Task.FromResult(new AssistantReply($"Respuesta a: {message}", AssistantIntent.Unknown, NextProposal));
    }
}

/// <summary><see cref="IProgress{T}"/> síncrono que guarda cada avance para inspeccionarlo.</summary>
internal sealed class RecordingProgress<T> : IProgress<T>
{
    public List<T> Items { get; } = [];

    public void Report(T value) => Items.Add(value);
}
