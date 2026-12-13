using System.Collections.ObjectModel;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Microsoft.Extensions.Logging;
using Nido.App.Services;
using Nido.Core.Abstractions;
using Nido.Core.UseCases.Tasks;

namespace Nido.App.ViewModels;

public sealed record ChatMessage(string Text, bool IsUser, string Time);

/// <summary>
/// Pantalla "Nido": la conversación escrita. Es la misma conversación que la de voz
/// (<see cref="ConversationService"/>) y responde el mismo asistente.
/// </summary>
public sealed partial class AssistantViewModel(
    AppInitializer initializer,
    IAssistant assistant,
    ConversationService conversation,
    GetTodayUseCase getToday,
    INavigationService navigation,
    ILogger<AssistantViewModel> logger) : ObservableObject
{
    public ObservableCollection<ChatMessage> Messages => conversation.Messages;

    public IReadOnlyList<string> Suggestions { get; } =
    [
        "¿Qué tengo hoy?",
        "¿Qué tengo en compras?",
        "Agrega pan y leche a compras",
        "Ya pagué la luz",
        "¿Ya compré aceite?",
        "¿Dónde dejé las llaves?",
    ];

    /// <summary>"Conoce tus 5 tareas pendientes".</summary>
    [ObservableProperty]
    public partial string Subtitle { get; set; } = "Tu asistente de tareas";

    [ObservableProperty]
    [NotifyCanExecuteChangedFor(nameof(SendCommand))]
    public partial string Draft { get; set; } = string.Empty;

    [ObservableProperty]
    [NotifyCanExecuteChangedFor(nameof(SendCommand))]
    public partial bool IsThinking { get; set; }

    public async Task LoadAsync()
    {
        try
        {
            await initializer.EnsureInitializedAsync();
            var today = await getToday.ExecuteAsync();
            var pending = today.PendingCount + today.Anytime.Count;
            Subtitle = pending == 0
                ? "No tienes nada pendiente"
                : $"Conoce tus {Formatting.Plural(pending, "tarea pendiente", "tareas pendientes")}";
        }
        catch (Exception ex)
        {
            logger.LogWarning(ex, "No se pudo contar los pendientes para el chat.");
        }
    }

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

    [RelayCommand]
    private Task BackAsync() => navigation.GoToTabAsync(AppShell.LastTab);

    [RelayCommand]
    private Task TalkAsync() => navigation.GoToTabAsync(AppRoutes.Talk);

    private async Task AskAsync(string text)
    {
        if (conversation.IsBusy)
        {
            return;
        }

        conversation.AddUser(text);
        conversation.IsBusy = true;
        IsThinking = true;

        try
        {
            await initializer.EnsureInitializedAsync();
            var reply = await assistant.ReplyAsync(text);
            conversation.AddNido(reply.Text);

            if (reply.Proposal is { } proposal)
            {
                await conversation.ReviewAsync(proposal);
                await LoadAsync();
            }
        }
        catch (Exception ex)
        {
            logger.LogError(ex, "El asistente falló al responder.");
            conversation.AddNido("Uy, algo salió mal. Inténtalo de nuevo.");
        }
        finally
        {
            conversation.IsBusy = false;
            IsThinking = false;
        }
    }
}
