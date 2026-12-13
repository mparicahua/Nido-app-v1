using System.Collections.ObjectModel;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Microsoft.Extensions.Logging;
using Nido.Core.Entities;
using Nido.Core.UseCases.Lists;
using Nido.Core.UseCases.Tasks;

namespace Nido.App.ViewModels;

/// <summary>Detalle de una lista: sus elementos y un campo para agregar más.</summary>
public sealed partial class ListDetailViewModel(
    GetListDetailUseCase getListDetail,
    CreateTaskUseCase createTask,
    CompleteTaskUseCase completeTask,
    ReopenTaskUseCase reopenTask,
    TimeProvider timeProvider,
    ILogger<ListDetailViewModel> logger) : ObservableObject, IQueryAttributable
{
    private Guid _listId;

    public ObservableCollection<TaskItemViewModel> Items { get; } = [];

    [ObservableProperty]
    public partial string Title { get; set; } = string.Empty;

    [ObservableProperty]
    public partial string Icon { get; set; } = string.Empty;

    [ObservableProperty]
    public partial Color Accent { get; set; } = Colors.Orange;

    [ObservableProperty]
    public partial string CountText { get; set; } = string.Empty;

    [ObservableProperty]
    [NotifyCanExecuteChangedFor(nameof(AddItemCommand))]
    public partial string NewItemText { get; set; } = string.Empty;

    public void ApplyQueryAttributes(IDictionary<string, object> query)
    {
        if (query.TryGetValue("id", out var value) && value is Guid id)
        {
            _listId = id;
        }
    }

    [RelayCommand]
    public async Task LoadAsync()
    {
        try
        {
            var (list, tasks) = await getListDetail.ExecuteAsync(_listId);

            Title = list.Name;
            Icon = list.Icon;
            Accent = Formatting.ParseColor(list.ColorHex);

            var now = timeProvider.GetUtcNow();
            Items.Clear();
            foreach (var task in tasks)
            {
                var meta = task.IsDone
                    ? $"Hecho {Formatting.DayAndTime(task.CompletedAt!.Value, now).ToLower(Formatting.Spanish)}"
                    : task.DueAt is { } due ? Formatting.DayAndTime(due, now) : string.Empty;
                Items.Add(new TaskItemViewModel(task.Id, task.Title, meta, Accent, task.IsDone, ToggleAsync));
            }

            var pending = tasks.Count(t => !t.IsDone);
            CountText = $"{Formatting.Plural(pending, "pendiente", "pendientes")} de {tasks.Count}";
        }
        catch (Exception ex)
        {
            logger.LogError(ex, "No se pudo cargar la lista {ListId}.", _listId);
        }
    }

    private bool CanAddItem() => !string.IsNullOrWhiteSpace(NewItemText);

    [RelayCommand(CanExecute = nameof(CanAddItem))]
    private async Task AddItemAsync()
    {
        try
        {
            await createTask.ExecuteAsync(new CreateTaskCommand(NewItemText, _listId));
            NewItemText = string.Empty;
            await LoadAsync();
        }
        catch (DomainException ex)
        {
            logger.LogWarning(ex, "No se pudo agregar el elemento.");
        }
    }

    private async Task ToggleAsync(TaskItemViewModel item)
    {
        try
        {
            _ = item.IsDone
                ? await reopenTask.ExecuteAsync(item.Id)
                : await completeTask.ExecuteAsync(item.Id);
            await LoadAsync();
        }
        catch (DomainException ex)
        {
            logger.LogWarning(ex, "No se pudo cambiar el estado de la tarea.");
        }
    }
}
