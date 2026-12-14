using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Microsoft.Extensions.Logging;
using Nido.App.Controls;
using Nido.App.Services;
using Nido.Core.Abstractions;
using Nido.Core.UseCases.Voice;

namespace Nido.App.ViewModels;

/// <summary>
/// Pantalla "Hablar con Nido": un turno de voz real (escuchar → pensar → responder en voz alta).
/// El flujo vive en <see cref="VoiceTurnUseCase"/>; aquí solo se traduce a estado de la interfaz.
/// Lo que se dice queda en la misma conversación que el chat (<see cref="ConversationService"/>).
/// </summary>
public sealed partial class TalkViewModel(
    AppInitializer initializer,
    VoiceTurnUseCase voiceTurn,
    ConversationService conversation,
    INavigationService navigation,
    ILogger<TalkViewModel> logger) : ObservableObject, IDisposable
{
    private const string IdleStatus = "Toca el orbe para hablar";

    private const string Greeting = "Dime algo, por ejemplo «agrega pan y leche a compras» o «ya compré aceite».";

    private CancellationTokenSource? _turn;
    private ChatMessage? _lastReply;
    private bool _replyShown;
    private bool _returningFromReview;

    public IReadOnlyList<string> Suggestions { get; } =
    [
        "¿Ya compré aceite?",
        "Agrega pan, leche y huevos a compras",
        "Ya pagué la luz",
        "¿Dónde dejé las llaves?",
    ];

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(IsBusy))]
    public partial OrbState OrbState { get; set; } = OrbState.Idle;

    [ObservableProperty]
    public partial string StatusText { get; set; } = IdleStatus;

    [ObservableProperty]
    public partial double Level { get; set; }

    /// <summary>Lo que se va reconociendo mientras el usuario habla.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasPartialTranscript))]
    public partial string PartialTranscript { get; set; } = string.Empty;

    public bool HasPartialTranscript => PartialTranscript.Length > 0;

    /// <summary>Si es <c>false</c>, Nido responde solo por escrito (útil en lugares silenciosos).</summary>
    [ObservableProperty]
    public partial bool SpeakReplies { get; set; } = true;

    public bool IsBusy => OrbState != OrbState.Idle;

    /// <summary>Lo último que dijo el usuario (texto grande de la pantalla).</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasLastHeard))]
    public partial string LastHeard { get; set; } = string.Empty;

    public bool HasLastHeard => LastHeard.Length > 0;

    /// <summary>Lo último que respondió Nido.</summary>
    [ObservableProperty]
    public partial string LastReply { get; set; } = Greeting;

    /// <summary>Tocar el orbe empieza a escuchar; tocarlo de nuevo detiene el turno.</summary>
    /// <remarks>Admite ejecuciones concurrentes: la segunda pulsación debe llegar para cancelar la primera.</remarks>
    [RelayCommand(AllowConcurrentExecutions = true)]
    private Task ToggleListeningAsync()
    {
        if (IsBusy)
        {
            Cancel();
            return Task.CompletedTask;
        }

        return conversation.IsBusy
            ? Task.CompletedTask
            : RunTurnAndReviewAsync((progress, ct) => voiceTurn.ListenAndReplyAsync(progress, SpeakReplies, ct));
    }

    [RelayCommand]
    private Task AskSuggestionAsync(string suggestion) =>
        IsBusy || conversation.IsBusy
            ? Task.CompletedTask
            : RunTurnAndReviewAsync((progress, ct) => voiceTurn.ReplyAsync(suggestion, progress, SpeakReplies, ct));

    /// <summary>✕: corta el turno y vuelve a la pantalla de la que vino.</summary>
    [RelayCommand]
    private Task CloseAsync() => LeaveAsync(AppShell.LastTab);

    /// <summary>✓: termina y abre la conversación completa en el chat.</summary>
    [RelayCommand]
    private Task OpenChatAsync() => LeaveAsync(AppRoutes.Assistant);

    /// <summary>
    /// Corta el turno y cambia de pantalla. Un error al navegar se registra en vez de propagarse:
    /// un comando que lanza una excepción cierra la app.
    /// </summary>
    private async Task LeaveAsync(string route)
    {
        Cancel();
        try
        {
            await navigation.GoToTabAsync(route);
        }
        catch (Exception ex)
        {
            logger.LogError(ex, "No se pudo abrir {Route} desde la voz.", route);
        }
    }

    /// <summary>Al abrir la pantalla con el micrófono, Nido empieza a escuchar sin otro toque.</summary>
    /// <remarks>Al volver de la confirmación de tareas no se escucha de nuevo: el usuario acaba de decidir.</remarks>
    public Task StartListeningAsync()
    {
        if (_returningFromReview)
        {
            _returningFromReview = false;
            return Task.CompletedTask;
        }

        return IsBusy ? Task.CompletedTask : ToggleListeningAsync();
    }

    /// <summary>Detiene el turno en curso (p. ej. al salir de la pantalla).</summary>
    /// <remarks>
    /// No libera el token: el turno cancelado aún puede estar usándolo (la voz, la red). Lo libera el
    /// propio turno al terminar.
    /// </remarks>
    public void Cancel()
    {
        _turn?.Cancel();
        _turn = null;
        ApplyPhase(VoicePhase.Idle);
    }

    public void Dispose() => Cancel();

    private void UserSaid(string text)
    {
        conversation.AddUser(text);
        LastHeard = text;
    }

    private void NidoSaid(string text, IReadOnlyList<ReplyBlock>? blocks = null)
    {
        _lastReply = conversation.AddNido(text, blocks);
        LastReply = text;
    }

    /// <summary>
    /// Ejecuta el turno y, si Nido propone tareas o cosas hechas, abre la confirmación cuando el turno
    /// ya terminó (el orbe vuelve al reposo mientras el usuario revisa).
    /// </summary>
    private async Task RunTurnAndReviewAsync(Func<IProgress<VoiceTurnUpdate>, CancellationToken, Task<VoiceTurnResult>> turn)
    {
        var result = await RunTurnAsync(turn);
        if (result?.Proposal is not { } proposal)
        {
            return;
        }

        try
        {
            _returningFromReview = true;
            await conversation.ReviewAsync(proposal);
            LastReply = conversation.Messages[^1].Text;
        }
        catch (Exception ex)
        {
            logger.LogError(ex, "Falló la confirmación de la propuesta.");
            NidoSaid("Uy, no pude abrir la confirmación. No guardé nada.");
        }
    }

    private async Task<VoiceTurnResult?> RunTurnAsync(Func<IProgress<VoiceTurnUpdate>, CancellationToken, Task<VoiceTurnResult>> turn)
    {
        var session = new CancellationTokenSource();
        _turn = session;
        _replyShown = false;
        conversation.IsBusy = true;

        try
        {
            await initializer.EnsureInitializedAsync();

            // Progress<T> captura el hilo de la interfaz: las actualizaciones llegan ahí.
            // Los avances que lleguen tarde de un turno ya cancelado se descartan.
            var progress = new Progress<VoiceTurnUpdate>(update =>
            {
                if (_turn == session)
                {
                    OnUpdate(update);
                }
            });
            var result = await turn(progress, session.Token);
            if (!_replyShown)
            {
                NidoSaid(result.ReplyText, result.Blocks);
            }
            else if (_lastReply is { } shown)
            {
                // La respuesta se mostró al empezar a leerla; las casillas llegan con el resultado.
                conversation.AttachBlocks(shown, result.Blocks);
            }

            if (result.SpeechOutputError is { } speechError)
            {
                logger.LogWarning(speechError, "No se pudo leer la respuesta en voz alta.");
                NidoSaid($"No pude leerte la respuesta en voz alta. Detalle: {Describe(speechError)}");
            }

            return result;
        }
        catch (OperationCanceledException)
        {
            // El usuario tocó el orbe otra vez o salió de la pantalla.
            return null;
        }
        catch (Exception ex) when (session.IsCancellationRequested)
        {
            // El usuario salió o detuvo el turno; el error es consecuencia de cortarlo (en Android,
            // cancelar la red cierra el socket). No se muestra nada: ya está en otra pantalla.
            logger.LogDebug(ex, "Turno de voz cancelado.");
            return null;
        }
        catch (Exception ex)
        {
            // OrbState aún muestra la última fase alcanzada: dice en qué paso falló.
            logger.LogError(ex, "Falló el turno de voz.");
            NidoSaid($"Uy, algo falló con la voz {StepName(OrbState)}. Detalle: {Describe(ex)}");
            return null;
        }
        finally
        {
            // La conversación queda libre salvo que otro turno ya haya empezado.
            if (_turn == session || _turn is null)
            {
                conversation.IsBusy = false;
            }

            // Solo el turno vigente devuelve la pantalla al reposo (otro pudo empezar ya).
            if (_turn == session)
            {
                _turn = null;
                ApplyPhase(VoicePhase.Idle);
            }

            session.Dispose();
        }
    }

    private void OnUpdate(VoiceTurnUpdate update)
    {
        switch (update.Phase)
        {
            case VoicePhase.Listening:
                if (update.Level is { } level)
                {
                    Level = level;
                }

                if (update.Text is { } partial)
                {
                    PartialTranscript = partial;
                }

                break;

            case VoicePhase.Thinking when update.Text is { } heard:
                PartialTranscript = string.Empty;
                UserSaid(heard);
                break;

            case VoicePhase.Speaking when update.Text is { } reply:
                NidoSaid(reply);
                _replyShown = true;
                _ = PulseWhileSpeakingAsync();
                break;
        }

        if (PhaseToOrb(update.Phase) != OrbState)
        {
            ApplyPhase(update.Phase);
        }
    }

    private void ApplyPhase(VoicePhase phase)
    {
        OrbState = PhaseToOrb(phase);
        StatusText = phase switch
        {
            VoicePhase.Listening => "Te escucho…",
            VoicePhase.Thinking => "Pensando…",
            VoicePhase.Speaking => "Nido está respondiendo",
            _ => IdleStatus,
        };

        if (phase is VoicePhase.Idle or VoicePhase.Thinking)
        {
            Level = 0;
        }

        if (phase is VoicePhase.Idle)
        {
            PartialTranscript = string.Empty;
        }
    }

    /// <summary>
    /// La síntesis de voz no informa volumen: mientras Nido habla, el orbe pulsa con una cadencia
    /// parecida a la del habla.
    /// </summary>
    private async Task PulseWhileSpeakingAsync()
    {
        var phase = 0d;
        while (OrbState == OrbState.Speaking)
        {
            phase += 0.5;
            var syllables = Math.Abs(Math.Sin(phase)) * (0.6 + (0.4 * Math.Sin(phase * 0.37)));
            Level = Math.Clamp(syllables * 0.6, 0, 1);
            await Task.Delay(60);
        }
    }

    /// <summary>En qué paso del turno iba Nido, para el mensaje de error.</summary>
    private static string StepName(OrbState state) => state switch
    {
        OrbState.Listening => "al escucharte",
        OrbState.Thinking => "al pensar la respuesta",
        OrbState.Speaking => "al leerte la respuesta",
        _ => "al empezar a escuchar",
    };

    /// <summary>
    /// El error real, en una línea. Nido es una app personal: ver el tipo y el mensaje en pantalla
    /// ayuda a diagnosticar en el celular sin conectar el depurador.
    /// </summary>
    private static string Describe(Exception ex)
    {
        var inner = ex is AggregateException { InnerException: { } first } ? first : ex;
        return $"{inner.GetType().Name}: {inner.Message}";
    }

    private static OrbState PhaseToOrb(VoicePhase phase) => phase switch
    {
        VoicePhase.Listening => OrbState.Listening,
        VoicePhase.Thinking => OrbState.Thinking,
        VoicePhase.Speaking => OrbState.Speaking,
        _ => OrbState.Idle,
    };
}
