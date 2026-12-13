using System.Collections.ObjectModel;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Microsoft.Extensions.Logging;
using Nido.App.Controls;
using Nido.App.Services;
using Nido.Core.Abstractions;

namespace Nido.App.ViewModels;

public sealed record TranscriptLine(string Speaker, string Text, bool IsUser);

/// <summary>
/// Pantalla "Hablar con Nido". En la fase 0 la voz se simula: el orbe recorre sus estados
/// (escuchar → pensar → hablar) y la respuesta sale del <see cref="IAssistant"/> local.
/// </summary>
public sealed partial class TalkViewModel(
    AppInitializer initializer,
    IAssistant assistant,
    ILogger<TalkViewModel> logger) : ObservableObject, IDisposable
{
    private static readonly string[] SimulatedUtterances =
    [
        "¿Ya compré aceite?",
        "¿Dónde dejé las llaves de repuesto?",
        "Recuerda que el código del portón es 4821",
    ];

    private int _nextUtterance;
    private CancellationTokenSource? _session;

    public ObservableCollection<TranscriptLine> Transcript { get; } =
    [
        new("Nido", "Hola. Toca el orbe o una sugerencia para empezar.", false),
    ];

    public IReadOnlyList<string> Suggestions { get; } =
    [
        "¿Ya compré aceite?",
        "¿Dónde dejé las llaves?",
        "¿Ya pagué la luz?",
    ];

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(IsBusy))]
    public partial OrbState OrbState { get; set; } = OrbState.Idle;

    [ObservableProperty]
    public partial string StatusText { get; set; } = "Toca el orbe para hablar";

    [ObservableProperty]
    public partial double Level { get; set; }

    public bool IsBusy => OrbState != OrbState.Idle;

    [RelayCommand]
    private Task ToggleListeningAsync()
    {
        if (IsBusy)
        {
            Cancel();
            return Task.CompletedTask;
        }

        var utterance = SimulatedUtterances[_nextUtterance++ % SimulatedUtterances.Length];
        return RunConversationAsync(utterance);
    }

    [RelayCommand]
    private Task AskSuggestionAsync(string suggestion) => IsBusy ? Task.CompletedTask : RunConversationAsync(suggestion);

    /// <summary>Detiene la simulación (p. ej. al salir de la pantalla).</summary>
    public void Cancel()
    {
        _session?.Cancel();
        _session?.Dispose();
        _session = null;
        ResetToIdle();
    }

    public void Dispose() => Cancel();

    private async Task RunConversationAsync(string utterance)
    {
        _session = new CancellationTokenSource();
        var ct = _session.Token;

        try
        {
            await initializer.EnsureInitializedAsync();

            OrbState = OrbState.Listening;
            StatusText = "Escuchando…";
            await SimulateLevelAsync(TimeSpan.FromSeconds(2.2), 0.85, ct);
            Transcript.Add(new TranscriptLine("Tú", utterance, true));

            OrbState = OrbState.Thinking;
            StatusText = "Pensando…";
            Level = 0;
            var replyTask = assistant.ReplyAsync(utterance, ct);
            await Task.WhenAll(replyTask, Task.Delay(TimeSpan.FromSeconds(1.2), ct));

            OrbState = OrbState.Speaking;
            StatusText = "Nido está respondiendo";
            Transcript.Add(new TranscriptLine("Nido", replyTask.Result.Text, false));
            await SimulateLevelAsync(TimeSpan.FromSeconds(2.4), 0.5, ct);
        }
        catch (OperationCanceledException)
        {
            // El usuario tocó el orbe de nuevo o salió de la pantalla.
        }
        catch (Exception ex)
        {
            logger.LogError(ex, "Falló la conversación simulada.");
        }
        finally
        {
            if (!ct.IsCancellationRequested)
            {
                ResetToIdle();
            }
        }
    }

    /// <summary>Genera un nivel de audio ficticio con ruido suave mientras dura el estado.</summary>
    private async Task SimulateLevelAsync(TimeSpan duration, double intensity, CancellationToken ct)
    {
        var end = DateTime.UtcNow + duration;
        var phase = 0d;
        while (DateTime.UtcNow < end)
        {
            phase += 0.45;
            var noise = (Math.Sin(phase) + Math.Sin(phase * 2.7) + Random.Shared.NextDouble()) / 3;
            Level = Math.Clamp(Math.Abs(noise) * intensity, 0, 1);
            await Task.Delay(50, ct);
        }
    }

    private void ResetToIdle()
    {
        OrbState = OrbState.Idle;
        StatusText = "Toca el orbe para hablar";
        Level = 0;
    }
}
