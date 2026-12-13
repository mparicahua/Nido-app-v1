using System.Collections.ObjectModel;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Microsoft.Extensions.Logging;
using Nido.App.Services;
using Nido.Core.Entities;
using Nido.Core.UseCases.Lists;

namespace Nido.App.ViewModels;

public sealed record ListCardViewModel(Guid Id, string Icon, string Name, Color Accent, string CountText, double Progress);

/// <summary>Pantalla "Listas": tarjetas con el avance de cada lista.</summary>
public sealed partial class ListsViewModel(
    AppInitializer initializer,
    GetListsOverviewUseCase getLists,
    CreateListUseCase createList,
    IDialogService dialogs,
    ILogger<ListsViewModel> logger) : ObservableObject
{
    private static readonly string[] Palette = ["#F2A65A", "#6CC3B5", "#8E9BFF", "#E58FA8", "#E8735A"];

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
                var count = s.TotalCount == 0
                    ? "Vacía"
                    : $"{Formatting.Plural(s.PendingCount, "pendiente", "pendientes")} · {s.TotalCount} en total";
                var progress = s.TotalCount == 0 ? 0 : (double)s.DoneCount / s.TotalCount;
                Lists.Add(new ListCardViewModel(s.List.Id, s.List.Icon, s.List.Name, Formatting.ParseColor(s.List.ColorHex), count, progress));
            }

            var pending = summaries.Sum(s => s.PendingCount);
            SummaryText = $"{Formatting.Plural(summaries.Count, "lista", "listas")} · {Formatting.Plural(pending, "cosa pendiente", "cosas pendientes")}";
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
    private Task OpenListAsync(ListCardViewModel card) =>
        Shell.Current.GoToAsync(Routes.ListDetail, new ShellNavigationQueryParameters { ["id"] = card.Id });

    [RelayCommand]
    private async Task CreateListAsync()
    {
        var name = await dialogs.PromptAsync("Nueva lista", "¿Cómo se llama?", "Ej.: Farmacia");
        if (string.IsNullOrWhiteSpace(name))
        {
            return;
        }

        try
        {
            await createList.ExecuteAsync(new CreateListCommand(name, "📝", Palette[Lists.Count % Palette.Length]));
            await LoadAsync();
        }
        catch (DomainException ex)
        {
            await dialogs.AlertAsync("No se pudo crear", ex.Message);
        }
    }
}
