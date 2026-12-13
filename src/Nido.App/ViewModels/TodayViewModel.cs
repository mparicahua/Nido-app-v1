using System.Collections.ObjectModel;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Microsoft.Extensions.Logging;
using Nido.App.Services;
using Nido.Core.Entities;
using Nido.Core.UseCases.Lists;
using Nido.Core.UseCases.Tasks;

namespace Nido.App.ViewModels;

/// <summary>Pantalla "Hoy": saludo, progreso del día y tareas agrupadas.</summary>
public sealed partial class TodayViewModel(
    AppInitializer initializer,
    GetTodayUseCase getToday,
    GetListsOverviewUseCase getLists,
    CompleteTaskUseCase completeTask,
    ReopenTaskUseCase reopenTask,
    TimeProvider timeProvider,
    ILogger<TodayViewModel> logger) : ObservableObject
{
    /// <summary>Nombre para el saludo. Configurable en una fase futura.</summary>
    private const string UserName = "Mharco";

    public ObservableCollection<TaskGroup> Groups { get; } = [];

    [ObservableProperty]
    public partial string Greeting { get; set; } = string.Empty;

    [ObservableProperty]
    public partial string DateText { get; set; } = string.Empty;

    [ObservableProperty]
    public partial string SummaryText { get; set; } = string.Empty;

    [ObservableProperty]
    public partial string ProgressText { get; set; } = string.Empty;

    [ObservableProperty]
    public partial double Progress { get; set; }

    [ObservableProperty]
    public partial bool IsRefreshing { get; set; }

    [RelayCommand]
    public async Task LoadAsync()
    {
        try
        {
            await initializer.EnsureInitializedAsync();

            var now = timeProvider.GetUtcNow();
            var overview = await getToday.ExecuteAsync();
            var lists = (await getLists.ExecuteAsync()).ToDictionary(s => s.List.Id, s => s.List);

            Greeting = $"{GreetingFor(now.ToLocalTime().Hour)}, {UserName}";
            DateText = Formatting.LongDate(now);
            Progress = overview.Progress;
            ProgressText = $"{overview.CompletedToday.Count} de {overview.TotalForToday} hechas";
            SummaryText = overview.PendingCount switch
            {
                0 when overview.TotalForToday > 0 => "Terminaste todo lo de hoy. ✨",
                0 => "Nada pendiente para hoy.",
                _ => $"Te {(overview.PendingCount == 1 ? "queda" : "quedan")} {Formatting.Plural(overview.PendingCount, "tarea", "tareas")} para hoy.",
            };

            Groups.Clear();
            AddGroup("Atrasadas", overview.Overdue, t => Formatting.DayAndTime(t.DueAt!.Value, now));
            AddGroup("Para hoy", overview.DueToday, t => Formatting.Time(t.DueAt!.Value));
            AddGroup("Cuando puedas", overview.Anytime, _ => string.Empty);
            AddGroup("Hechas hoy", overview.CompletedToday, t => $"Hecha a las {Formatting.Time(t.CompletedAt!.Value)}");

            void AddGroup(string title, IReadOnlyList<TaskItem> tasks, Func<TaskItem, string> when)
            {
                if (tasks.Count == 0)
                {
                    return;
                }

                Groups.Add(new TaskGroup(title, tasks.Select(t => ToViewModel(t, when(t), lists))));
            }
        }
        catch (Exception ex)
        {
            logger.LogError(ex, "No se pudo cargar la pantalla Hoy.");
        }
        finally
        {
            IsRefreshing = false;
        }
    }

    private TaskItemViewModel ToViewModel(TaskItem task, string when, Dictionary<Guid, TaskList> lists)
    {
        var list = task.ListId is { } id && lists.TryGetValue(id, out var l) ? l : null;
        var parts = new[] { list is null ? null : $"{list.Icon} {list.Name}", when }.Where(p => !string.IsNullOrEmpty(p));
        var accent = Formatting.ParseColor(list?.ColorHex ?? "#B3A699");
        return new TaskItemViewModel(task.Id, task.Title, string.Join(" · ", parts), accent, task.IsDone, ToggleAsync);
    }

    private async Task ToggleAsync(TaskItemViewModel item)
    {
        try
        {
            if (item.IsDone)
            {
                await reopenTask.ExecuteAsync(item.Id);
            }
            else
            {
                await completeTask.ExecuteAsync(item.Id);
            }

            item.IsDone = !item.IsDone;
            await LoadAsync();
        }
        catch (DomainException ex)
        {
            logger.LogWarning(ex, "No se pudo cambiar el estado de la tarea.");
        }
    }

    private static string GreetingFor(int hour) => hour switch
    {
        < 6 => "Buenas noches",
        < 12 => "Buenos días",
        < 20 => "Buenas tardes",
        _ => "Buenas noches",
    };
}
