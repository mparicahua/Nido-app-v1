using Nido.Core.Abstractions;
using Nido.Core.UseCases.Assistant;

namespace Nido.App.Services;

/// <summary>Navegación de Shell detrás de una interfaz para que los ViewModels no dependan de <see cref="Shell"/>.</summary>
public interface INavigationService
{
    Task GoToListAsync(Guid listId);

    /// <summary>Abre la Semana que contiene <paramref name="date"/>, con ese día elegido.</summary>
    Task GoToWeekAsync(DateOnly date);

    /// <summary>Abre una de las pantallas principales (<see cref="AppRoutes"/>).</summary>
    Task GoToTabAsync(string route);

    /// <summary>
    /// Abre la pantalla "Entendí N tareas" y espera a que el usuario guarde o cancele.
    /// </summary>
    /// <returns>Lo que se guardó, o <c>null</c> si el usuario canceló o volvió atrás.</returns>
    Task<ProposalResult?> ReviewProposalAsync(TaskProposal proposal);

    Task GoBackAsync();
}

/// <summary>
/// Una propuesta en revisión: viaja a la pantalla de confirmación y devuelve el resultado a quien la abrió.
/// </summary>
public sealed class ProposalReview(TaskProposal proposal)
{
    private readonly TaskCompletionSource<ProposalResult?> _completion = new(TaskCreationOptions.RunContinuationsAsynchronously);

    public TaskProposal Proposal { get; } = proposal;

    public Task<ProposalResult?> Completion => _completion.Task;

    /// <summary>Cierra la revisión; solo cuenta la primera llamada (guardar y luego salir no la cambia).</summary>
    public void Complete(ProposalResult? result) => _completion.TrySetResult(result);
}

public sealed class ShellNavigationService : INavigationService
{
    public const string ReviewParameter = "review";

    public Task GoToListAsync(Guid listId) =>
        Shell.Current.GoToAsync(AppRoutes.ListDetail, new ShellNavigationQueryParameters { ["id"] = listId });

    public Task GoToWeekAsync(DateOnly date) =>
        Shell.Current.GoToAsync(AppRoutes.Week, new ShellNavigationQueryParameters { ["date"] = date });

    public Task GoToTabAsync(string route) => Shell.Current.GoToAsync($"//{route}");

    public async Task<ProposalResult?> ReviewProposalAsync(TaskProposal proposal)
    {
        var review = new ProposalReview(proposal);
        await Shell.Current.GoToAsync(AppRoutes.ConfirmTasks, new ShellNavigationQueryParameters { [ReviewParameter] = review });
        return await review.Completion;
    }

    public Task GoBackAsync() => Shell.Current.GoToAsync("..");
}
