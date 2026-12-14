using System.Collections.ObjectModel;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Microsoft.Extensions.Logging;
using Nido.App.Services;
using Nido.Core.Abstractions;
using Nido.Core.Entities;
using Nido.Core.UseCases.Lists;
using Nido.Core.UseCases.Tasks;

namespace Nido.App.ViewModels;

/// <summary>Pantalla "Hoy": saludo, semana, resumen de Nido, filtros por lista y agenda del día.</summary>
public sealed partial class TodayViewModel(
    AppInitializer initializer,
    GetTodayUseCase getToday,
    GetWeekUseCase getWeek,
    GetListsOverviewUseCase getLists,
    CompleteTaskUseCase completeTask,
    ReopenTaskUseCase reopenTask,
    ISpeechOutput speech,
    INavigationService navigation,
    TimeProvider timeProvider,
    ILogger<TodayViewModel> logger) : ObservableObject
{
    /// <summary>Nombre para el saludo. Configurable en una fase futura.</summary>
    private const string UserName = "Mharco";

    private TodayOverview? _overview;
    private Dictionary<Guid, TaskList> _lists = [];
    private Guid? _filter;
    private CancellationTokenSource? _speaking;

    public ObservableCollection<TaskGroup> Groups { get; } = [];

    public ObservableCollection<WeekDayViewModel> WeekDays { get; } = [];

    public ObservableCollection<FilterChipViewModel> Filters { get; } = [];

    public string AvatarInitial { get; } = UserName[..1];

    [ObservableProperty]
    public partial string Greeting { get; set; } = string.Empty;

    [ObservableProperty]
    public partial string DateText { get; set; } = string.Empty;

    /// <summary>Titular en tres partes; la del medio va en cursiva y en el color de acento.</summary>
    [ObservableProperty]
    public partial string HeadlineLead { get; set; } = string.Empty;

    [ObservableProperty]
    public partial string HeadlineAccent { get; set; } = string.Empty;

    [ObservableProperty]
    public partial string HeadlineTail { get; set; } = string.Empty;

    /// <summary>Texto de la tarjeta "Resumen de Nido".</summary>
    [ObservableProperty]
    public partial string SummaryText { get; set; } = string.Empty;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(ListenText))]
    public partial bool IsSpeaking { get; set; }

    public string ListenText => IsSpeaking ? "Detener" : "Escuchar";

    [ObservableProperty]
    public partial bool IsRefreshing { get; set; }

    [RelayCommand]
    public async Task LoadAsync()
    {
        try
        {
            await initializer.EnsureInitializedAsync();

            var now = timeProvider.GetUtcNow();
            _overview = await getToday.ExecuteAsync();
            var summaries = await getLists.ExecuteAsync();
            _lists = summaries.ToDictionary(s => s.List.Id, s => s.List);
            var week = await getWeek.ExecuteAsync();

            Greeting = $"{GreetingFor(now.ToLocalTime().Hour)}, {UserName}";
            DateText = Formatting.LongDate(now);
            SetHeadline(_overview);
            SummaryText = BuildSummary(_overview, now);

            WeekDays.Clear();
            foreach (var day in week)
            {
                var letter = day.Date.ToString("ddd", Formatting.Spanish).TrimEnd('.');
                WeekDays.Add(new WeekDayViewModel(
                    char.ToUpper(letter[0], Formatting.Spanish) + letter[1..],
                    day.Date.Day.ToString(Formatting.Spanish),
                    day.IsToday,
                    day.PendingCount > 0,
                    new AsyncRelayCommand(() => OpenWeekAsync(day.Date))));
            }

            if (_filter is { } selected && !_lists.ContainsKey(selected))
            {
                _filter = null;
            }

            Filters.Clear();
            var all = _overview.PendingCount + _overview.Anytime.Count;
            Filters.Add(new FilterChipViewModel(null, $"Todas · {all}", Colors.Transparent, SelectFilterAsync) { IsSelected = _filter is null });
            foreach (var s in summaries.Where(s => s.PendingCount > 0))
            {
                Filters.Add(new FilterChipViewModel(s.List.Id, s.List.Name, CategoryPalette.For(s.List.ColorHex).Ink, SelectFilterAsync)
                {
                    IsSelected = _filter == s.List.Id,
                });
            }

            BuildAgenda(now);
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

    /// <summary>Abre la Semana en el día tocado de la tira.</summary>
    private async Task OpenWeekAsync(DateOnly date)
    {
        try
        {
            await navigation.GoToWeekAsync(date);
        }
        catch (Exception ex)
        {
            logger.LogError(ex, "No se pudo abrir la Semana.");
        }
    }

    /// <summary>Lee el resumen en voz alta; si ya está hablando, lo detiene.</summary>
    [RelayCommand]
    private async Task ListenAsync()
    {
        if (_speaking is not null)
        {
            await _speaking.CancelAsync();
            return;
        }

        using var cts = new CancellationTokenSource();
        _speaking = cts;
        IsSpeaking = true;
        try
        {
            await speech.SpeakAsync(SummaryText, cts.Token);
        }
        catch (OperationCanceledException)
        {
            // El usuario lo detuvo.
        }
        catch (Exception ex)
        {
            logger.LogWarning(ex, "No se pudo leer el resumen en voz alta.");
        }
        finally
        {
            _speaking = null;
            IsSpeaking = false;
        }
    }

    [RelayCommand]
    private Task AskAsync() => navigation.GoToTabAsync(AppRoutes.Assistant);

    /// <summary>La inicial del saludo abre Perfil, como en el diseño.</summary>
    [RelayCommand]
    private Task OpenProfileAsync() => navigation.GoToTabAsync(AppRoutes.Profile);

    /// <summary>Detiene la lectura si el usuario sale de la pantalla.</summary>
    public void StopSpeaking() => _speaking?.Cancel();

    private Task SelectFilterAsync(FilterChipViewModel chip)
    {
        _filter = chip.ListId;
        foreach (var f in Filters)
        {
            f.IsSelected = f.ListId == _filter;
        }

        BuildAgenda(timeProvider.GetUtcNow());
        return Task.CompletedTask;
    }

    private void BuildAgenda(DateTimeOffset now)
    {
        Groups.Clear();
        if (_overview is null)
        {
            return;
        }

        var overdue = Filter(_overview.Overdue);
        var dueToday = Filter(_overview.DueToday);
        var anytime = Filter(_overview.Anytime);
        var done = Filter(_overview.CompletedToday);

        AddGroup("Atrasadas", overdue.Select(t => Row(t, ShortDay(t.DueAt!.Value, now), Formatting.DayAndTime(t.DueAt!.Value, now), false)));

        // La línea "Ahora" va antes de la primera tarea que todavía no llega.
        var next = dueToday.FirstOrDefault(t => t.DueAt > now);
        AddGroup("Agenda de hoy", dueToday.Select(t => Row(t, Formatting.Time(t.DueAt!.Value), string.Empty, ReferenceEquals(t, next))));
        AddGroup("Cuando puedas", anytime.Select(t => Row(t, string.Empty, string.Empty, false)));
        AddGroup("Hechas hoy", done.Select(t => Row(t, Formatting.Time(t.CompletedAt!.Value), "Hecha", false)));

        void AddGroup(string title, IEnumerable<TaskItemViewModel> rows)
        {
            var group = new TaskGroup(title, rows);
            if (group.Count > 0)
            {
                Groups.Add(group);
            }
        }
    }

    private List<TaskItem> Filter(IReadOnlyList<TaskItem> tasks) =>
        _filter is { } id ? tasks.Where(t => t.ListId == id).ToList() : tasks.ToList();

    private TaskItemViewModel Row(TaskItem task, string time, string when, bool nowBefore)
    {
        var list = task.ListId is { } id && _lists.TryGetValue(id, out var l) ? l : null;
        var repeat = task.IsDone ? string.Empty : Formatting.Repeat(task.Repeat, task.DueAt);
        var parts = new[] { list?.Name, when, repeat }.Where(p => !string.IsNullOrEmpty(p));
        var accent = list is null ? CategoryPalette.Neutral : CategoryPalette.For(list.ColorHex).Ink;
        return new TaskItemViewModel(task.Id, task.Title, string.Join(" · ", parts), accent, task.IsDone, ToggleAsync)
        {
            TimeText = time,
            ShowNowBefore = nowBefore,
        };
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

    private void SetHeadline(TodayOverview overview)
    {
        if (overview.PendingCount > 0)
        {
            HeadlineLead = "Hoy tienes ";
            HeadlineAccent = Formatting.Plural(overview.PendingCount, "cosa", "cosas");
            HeadlineTail = overview.PendingCount == 1 ? " pendiente." : " pendientes.";
        }
        else if (overview.TotalForToday > 0)
        {
            HeadlineLead = "Terminaste ";
            HeadlineAccent = "todo";
            HeadlineTail = " lo de hoy.";
        }
        else
        {
            HeadlineLead = "Tu día está ";
            HeadlineAccent = "despejado";
            HeadlineTail = ".";
        }
    }

    private static string BuildSummary(TodayOverview overview, DateTimeOffset now)
    {
        var parts = new List<string>();
        var next = overview.DueToday.FirstOrDefault(t => t.DueAt > now);
        if (next is not null)
        {
            parts.Add($"Lo próximo es «{next.Title}» a las {Formatting.Time(next.DueAt!.Value)}.");
        }

        if (overview.Overdue.Count > 0)
        {
            parts.Add($"Tienes {Formatting.Plural(overview.Overdue.Count, "tarea atrasada", "tareas atrasadas")}.");
        }

        if (overview.CompletedToday.Count > 0)
        {
            parts.Add($"Ya hiciste {Formatting.Plural(overview.CompletedToday.Count, "cosa", "cosas")} hoy.");
        }

        if (overview.Anytime.Count > 0)
        {
            parts.Add($"Y {Formatting.Plural(overview.Anytime.Count, "pendiente", "pendientes")} sin fecha, para cuando puedas.");
        }

        return parts.Count == 0
            ? "No hay nada para hoy. Dime qué tienes en mente y lo anoto."
            : string.Join(" ", parts);
    }

    private static string ShortDay(DateTimeOffset moment, DateTimeOffset now)
    {
        var local = moment.ToLocalTime();
        return (now.ToLocalTime().Date - local.Date).Days == 1
            ? "Ayer"
            : local.ToString("d MMM", Formatting.Spanish).TrimEnd('.');
    }

    private static string GreetingFor(int hour) => hour switch
    {
        < 6 => "Buenas noches",
        < 12 => "Buenos días",
        < 20 => "Buenas tardes",
        _ => "Buenas noches",
    };
}
