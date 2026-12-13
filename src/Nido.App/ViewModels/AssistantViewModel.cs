using System.Collections.ObjectModel;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Microsoft.Extensions.Logging;
using Nido.App.Services;
using Nido.Core.Abstractions;

namespace Nido.App.ViewModels;

public sealed record ChatMessage(string Text, bool IsUser, string Time);

/// <summary>Pantalla "Asistente": conversación escrita con Nido.</summary>
public sealed partial class AssistantViewModel : ObservableObject
{
    private readonly AppInitializer _initializer;
    private readonly IAssistant _assistant;
    private readonly TimeProvider _timeProvider;
    private readonly ILogger<AssistantViewModel> _logger;

    public AssistantViewModel(AppInitializer initializer, IAssistant assistant, TimeProvider timeProvider, ILogger<AssistantViewModel> logger)
    {
        _initializer = initializer;
        _assistant = assistant;
        _timeProvider = timeProvider;
        _logger = logger;

        Messages.Add(NidoSays("Hola, soy Nido. Puedo contarte cuándo hiciste algo, guardar cosas que quieras recordar y encontrarlas después."));
        Messages.Add(NidoSays("Prueba con una de las sugerencias de abajo."));
    }

    public ObservableCollection<ChatMessage> Messages { get; } = [];

    public IReadOnlyList<string> Suggestions { get; } =
    [
        "¿Ya compré aceite?",
        "¿Dónde dejé las llaves?",
        "Recuerda que el wifi del depa es nido2026",
        "¿Cuál es la talla de zapatos de mamá?",
    ];

    [ObservableProperty]
    [NotifyCanExecuteChangedFor(nameof(SendCommand))]
    public partial string Draft { get; set; } = string.Empty;

    [ObservableProperty]
    public partial bool IsThinking { get; set; }

    private bool CanSend() => !string.IsNullOrWhiteSpace(Draft) && !IsThinking;

    [RelayCommand(CanExecute = nameof(CanSend))]
    private async Task SendAsync()
    {
        var text = Draft.Trim();
        Draft = string.Empty;
        await AskAsync(text);
    }

    [RelayCommand]
    private Task UseSuggestionAsync(string suggestion) => IsThinking ? Task.CompletedTask : AskAsync(suggestion);

    private async Task AskAsync(string text)
    {
        Messages.Add(new ChatMessage(text, true, Now()));
        IsThinking = true;
        SendCommand.NotifyCanExecuteChanged();

        try
        {
            await _initializer.EnsureInitializedAsync();
            var reply = await _assistant.ReplyAsync(text);
            await Task.Delay(400); // pausa breve para que la respuesta no se sienta brusca
            Messages.Add(NidoSays(reply.Text));
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "El asistente falló al responder.");
            Messages.Add(NidoSays("Uy, algo salió mal. Inténtalo de nuevo."));
        }
        finally
        {
            IsThinking = false;
            SendCommand.NotifyCanExecuteChanged();
        }
    }

    private ChatMessage NidoSays(string text) => new(text, false, Now());

    private string Now() => Formatting.Time(_timeProvider.GetUtcNow());
}
