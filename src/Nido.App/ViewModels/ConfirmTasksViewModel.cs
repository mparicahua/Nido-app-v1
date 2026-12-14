using System.Collections.ObjectModel;
using System.ComponentModel;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Microsoft.Extensions.Logging;
using Nido.App.Services;
using Nido.Core.Abstractions;
using Nido.Core.Entities;
using Nido.Core.UseCases.Assistant;

namespace Nido.App.ViewModels;

/// <summary>Un elemento de la propuesta: se puede desmarcar y, si es nuevo, corregir su título.</summary>
public sealed partial class ProposedTaskViewModel : ObservableObject
{
    public ProposedTaskViewModel(ProposedTask proposed, DateTimeOffset now)
    {
        Proposed = proposed;
        Title = proposed.Title;

        var details = new List<string>();
        switch (proposed.Kind)
        {
            case ProposedTaskKind.CompleteExisting:
                details.Add("Ya estaba en tus pendientes · se marca como hecha");
                break;
            case ProposedTaskKind.LogDoneNew:
                details.Add("Nueva · se registra como hecha hoy");
                break;
            case ProposedTaskKind.Update when proposed.PreviousTitle is { } previous && previous != proposed.Title:
                details.Add($"Antes: {previous}");
                break;
            case ProposedTaskKind.Delete:
                details.Add("Se borra");
                break;
        }

        if (proposed.ListName is { } list)
        {
            details.Add(list);
        }

        if (proposed.DueAt is { } due)
        {
            details.Add(Formatting.DayAndTime(due, now));
        }

        if (proposed.Repeat is { } repeat)
        {
            details.Add(repeat == TaskRepeat.None ? "Ya no se repite" : Formatting.Repeat(repeat, proposed.DueAt));
        }

        Detail = string.Join(" · ", details);
    }

    public ProposedTask Proposed { get; }

    [ObservableProperty]
    public partial bool IsSelected { get; set; } = true;

    [ObservableProperty]
    public partial string Title { get; set; }

    /// <summary>Una tarea existente conserva su título; lo nuevo se puede corregir (el reconocimiento de voz se equivoca).</summary>
    public bool IsTitleEditable => Proposed.Kind is not (ProposedTaskKind.CompleteExisting or ProposedTaskKind.Delete);

    public string Detail { get; }

    public bool HasDetail => Detail.Length > 0;

    public bool IsValid => !string.IsNullOrWhiteSpace(Title) && Title.Trim().Length <= TaskItem.MaxTitleLength;

    public ProposedTask ToConfirmed() => Proposed with { Title = Title.Trim() };

    [RelayCommand]
    private void ToggleSelected() => IsSelected = !IsSelected;
}

/// <summary>Pantalla "Entendí N tareas": revisar lo que entendió Nido antes de guardarlo.</summary>
public sealed partial class ConfirmTasksViewModel(
    ApplyTaskProposalUseCase applyProposal,
    ReminderService reminders,
    INavigationService navigation,
    TimeProvider timeProvider,
    ILogger<ConfirmTasksViewModel> logger) : ObservableObject, IQueryAttributable
{
    private ProposalReview? _review;

    public ObservableCollection<ProposedTaskViewModel> Items { get; } = [];

    [ObservableProperty]
    public partial string Heading { get; set; } = string.Empty;

    [ObservableProperty]
    public partial string Subheading { get; set; } = string.Empty;

    [ObservableProperty]
    [NotifyCanExecuteChangedFor(nameof(SaveCommand))]
    public partial string SaveText { get; set; } = "Guardar";

    [ObservableProperty]
    [NotifyCanExecuteChangedFor(nameof(SaveCommand))]
    public partial bool IsSaving { get; set; }

    public void ApplyQueryAttributes(IDictionary<string, object> query)
    {
        if (!query.TryGetValue(ShellNavigationService.ReviewParameter, out var value) || value is not ProposalReview review)
        {
            return;
        }

        _review = review;
        var proposal = review.Proposal;
        var now = timeProvider.GetUtcNow();

        foreach (var item in Items)
        {
            item.PropertyChanged -= OnItemChanged;
        }

        Items.Clear();
        foreach (var proposed in proposal.Items)
        {
            var item = new ProposedTaskViewModel(proposed, now);
            item.PropertyChanged += OnItemChanged;
            Items.Add(item);
        }

        var count = proposal.Items.Count;
        Heading = proposal.Intent switch
        {
            AssistantIntent.LogDone => count == 1 ? "¿Lo marco como hecho?" : $"Entendí {count} cosas hechas",
            AssistantIntent.EditTask => "¿Cambio esta tarea?",
            AssistantIntent.DeleteTasks => count == 1 ? "¿Borro esta tarea?" : $"¿Borro {count} tareas?",
            _ => count == 1 ? "Entendí 1 tarea" : $"Entendí {count} tareas",
        };
        Subheading = proposal.Intent == AssistantIntent.DeleteTasks
            ? "Quita la marca de lo que no quieras borrar."
            : "Revisa antes de guardar: puedes corregir el texto o quitar lo que no va.";
        UpdateSaveText();
    }

    private bool CanSave() => !IsSaving && Items.Any(i => i.IsSelected) && Items.Where(i => i.IsSelected).All(i => i.IsValid);

    [RelayCommand(CanExecute = nameof(CanSave))]
    private async Task SaveAsync()
    {
        if (_review is null)
        {
            return;
        }

        IsSaving = true;
        try
        {
            var confirmed = Items.Where(i => i.IsSelected).Select(i => i.ToConfirmed()).ToList();
            var result = await applyProposal.ExecuteAsync(confirmed, _review.Proposal.Source);
            _review.Complete(result);
            await navigation.GoBackAsync();

            // Una tarea con hora recién guardada ya tiene su aviso.
            await reminders.SyncAsync(askPermission: true);
        }
        catch (Exception ex)
        {
            logger.LogError(ex, "No se pudo guardar la propuesta.");
            Subheading = "No pude guardar. Inténtalo de nuevo.";
        }
        finally
        {
            IsSaving = false;
        }
    }

    [RelayCommand]
    private async Task CancelAsync()
    {
        _review?.Complete(null);
        await navigation.GoBackAsync();
    }

    /// <summary>Al salir con el botón Atrás cuenta como cancelar.</summary>
    public void OnClosed() => _review?.Complete(null);

    private void OnItemChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName is nameof(ProposedTaskViewModel.IsSelected) or nameof(ProposedTaskViewModel.Title))
        {
            UpdateSaveText();
        }
    }

    private void UpdateSaveText()
    {
        var selected = Items.Count(i => i.IsSelected);
        var verb = _review?.Proposal.Intent == AssistantIntent.DeleteTasks ? "Borrar" : "Guardar";
        SaveText = selected == Items.Count ? verb : $"{verb} {selected} de {Items.Count}";
        SaveCommand.NotifyCanExecuteChanged();
    }
}
