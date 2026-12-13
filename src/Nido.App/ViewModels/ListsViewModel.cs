using System.Collections.ObjectModel;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Microsoft.Extensions.Logging;
using Nido.App.Services;
using Nido.Core.Entities;
using Nido.Core.UseCases.Lists;

namespace Nido.App.ViewModels;

/// <summary>Tarjeta pastel de una lista.</summary>
/// <param name="Count">Pendientes, en grande.</param>
/// <param name="Subtitle">"3 hechas de 7", "Vacía"…</param>
public sealed record ListCardViewModel(Guid Id, string Icon, string Name, string Count, string Subtitle, Color Background, Color Deep);

/// <summary>Pantalla "Listas": tarjetas con el avance de cada lista.</summary>
public sealed partial class ListsViewModel(
    AppInitializer initializer,
    GetListsOverviewUseCase getLists,
    CreateListUseCase createList,
    IDialogService dialogs,
    INavigationService navigation,
    ILogger<ListsViewModel> logger) : ObservableObject
{
    public ObservableCollection<ListCardViewModel> Lists { get; } = [];

    [ObservableProperty]
    public partial bool IsRefreshing { get; set; }

    [ObservableProperty]
    public partial string SummaryText { get; set; } = string.Empty;

    [RelayCommand]
    public async Task LoadAsync()
    {
        try
        {
            await initializer.EnsureInitializedAsync();
            var summaries = await getLists.ExecuteAsync();

            Lists.Clear();
            foreach (var s in summaries)
            {
                var subtitle = s.TotalCount == 0
                    ? "Vacía"
                    : s.PendingCount == 0 ? "Todo hecho" : $"{(s.PendingCount == 1 ? "pendiente" : "pendientes")} · {s.DoneCount} {(s.DoneCount == 1 ? "hecha" : "hechas")}";
                var colors = CategoryPalette.For(s.List.ColorHex);
                Lists.Add(new ListCardViewModel(
                    s.List.Id,
                    s.List.Icon,
                    s.List.Name,
                    s.PendingCount.ToString(Formatting.Spanish),
                    subtitle,
                    colors.Pastel,
                    colors.Deep));
            }

            var pending = summaries.Sum(s => s.PendingCount);
            SummaryText = $"{Formatting.Plural(summaries.Count, "categoría", "categorías")} · {Formatting.Plural(pending, "pendiente", "pendientes")}";
        }
        catch (Exception ex)
        {
            logger.LogError(ex, "No se pudieron cargar las listas.");
        }
        finally
        {
            IsRefreshing = false;
        }
    }

    [RelayCommand]
    private Task OpenListAsync(ListCardViewModel card) => navigation.GoToListAsync(card.Id);

    [RelayCommand]
    private async Task CreateListAsync()
    {
        var name = await dialogs.PromptAsync("Nueva categoría", "¿Cómo se llama?", "Ej.: Farmacia");
        if (string.IsNullOrWhiteSpace(name))
        {
            return;
        }

        try
        {
            await createList.ExecuteAsync(new CreateListCommand(name, "📝", CategoryPalette.NewListColors[Lists.Count % CategoryPalette.NewListColors.Count]));
            await LoadAsync();
        }
        catch (DomainException ex)
        {
            await dialogs.AlertAsync("No se pudo crear", ex.Message);
        }
    }
}
