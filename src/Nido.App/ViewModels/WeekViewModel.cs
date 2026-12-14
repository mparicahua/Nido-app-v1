using System.Collections.ObjectModel;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Microsoft.Extensions.Logging;
using Nido.App.Services;
using Nido.Core.Entities;
using Nido.Core.UseCases.Lists;
using Nido.Core.UseCases.Tasks;
using Nido.Core.UseCases.Week;

namespace Nido.App.ViewModels;

/// <summary>
/// Pantalla "Semana": la tira de lunes a domingo, el día elegido con sus tareas y los eventos del
/// calendario del teléfono, y la tarjeta que avisa cuando una tarea choca con un evento.
/// </summary>
public sealed partial class WeekViewModel(
    AppInitializer initializer,
    GetWeekAgendaUseCase getAgenda,
    GetListsOverviewUseCase getLists,
    RescheduleTaskUseCase rescheduleTask,
    CalendarAccess calendarAccess,
    ReminderService reminders,
    INavigationService navigation,
    IPreferences preferences,
    TimeProvider timeProvider,
    ILogger<WeekViewModel> logger) : ObservableObject, IQueryAttributable
{
    /// <summary>Choques que el usuario decidió dejar así ("tarea@hora"), para no volver a mostrarlos.</summary>
    private const string DismissedKey = "choques_ignorados";

    private DateOnly _selected;
    private WeekAgenda? _agenda;
    private Dictionary<Guid, TaskList> _lists = [];
    private ScheduleClash? _clash;
    private bool _loading;

    public ObservableCollection<WeekStripDayViewModel> Days { get; } = [];

    public ObservableCollection<AgendaRowViewModel> Rows { get; } = [];

    [ObservableProperty]
    public partial string MonthText { get; set; } = string.Empty;

    [ObservableProperty]
    public partial string YearText { get; set; } = string.Empty;

    /// <summary>Mostrar los eventos del calendario del teléfono.</summary>
    [ObservableProperty]
    public partial bool CalendarEnabled { get; set; }

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasCalendarNote))]
    public partial string CalendarNote { get; set; } = string.Empty;

    public bool HasCalendarNote => CalendarNote.Length > 0;

    /// <summary>"Viernes 25".</summary>
    [ObservableProperty]
    public partial string DayTitle { get; set; } = string.Empty;

    /// <summary>"3 tareas · 3 del calendario".</summary>
    [ObservableProperty]
    public partial string DayCountText { get; set; } = string.Empty;

    [ObservableProperty]
    public partial bool IsEmpty { get; set; }

    [ObservableProperty]
    public partial string EmptyText { get; set; } = string.Empty;

    /// <summary>Tarjeta del choque: "El viernes a las 11:00 «Reunión» choca con " + tarea + resto.</summary>
    [ObservableProperty]
    public partial bool HasClash { get; set; }

    [ObservableProperty]
    public partial string ClashLead { get; set; } = string.Empty;

    [ObservableProperty]
    public partial string ClashTask { get; set; } = string.Empty;

    [ObservableProperty]
    public partial string ClashTail { get; set; } = string.Empty;

    [ObservableProperty]
    public partial bool CanMove { get; set; }

    [ObservableProperty]
    public partial string MoveText { get; set; } = string.Empty;

    public void ApplyQueryAttributes(IDictionary<string, object> query)
    {
        if (query.TryGetValue("date", out var value) && value is DateOnly date)
        {
            _selected = date;
        }
    }

    [RelayCommand]
    public async Task LoadAsync()
    {
        try
        {
            await initializer.EnsureInitializedAsync();
            if (_selected == default)
            {
                _selected = Today();
            }

            _loading = true;
            CalendarEnabled = calendarAccess.IsEnabled;
            _loading = false;

            _lists = (await getLists.ExecuteAsync()).ToDictionary(s => s.List.Id, s => s.List);
            _agenda = await getAgenda.ExecuteAsync(_selected, CalendarEnabled);
            Build();
        }
        catch (Exception ex)
        {
            logger.LogError(ex, "No se pudo cargar la semana.");
            EmptyText = "No pude cargar la semana.";
            IsEmpty = true;
        }
        finally
        {
            _loading = false;
        }
    }

    [RelayCommand]
    private Task PreviousWeekAsync()
    {
        _selected = _selected.AddDays(-7);
        return LoadAsync();
    }

    [RelayCommand]
    private Task NextWeekAsync()
    {
        _selected = _selected.AddDays(7);
        return LoadAsync();
    }

    [RelayCommand]
    private Task BackAsync() => navigation.GoBackAsync();

    /// <summary>Mueve la tarea que choca a la hora libre propuesta.</summary>
    [RelayCommand(AllowConcurrentExecutions = false)]
    private async Task MoveAsync()
    {
        var clash = _clash;
        if (clash?.SuggestedStart is not { } start)
        {
            return;
        }

        try
        {
            await rescheduleTask.ExecuteAsync(clash.TaskId, start);
            await reminders.SyncAsync();
            await LoadAsync();
        }
        catch (Exception ex)
        {
            logger.LogError(ex, "No se pudo mover la tarea.");
            ClashTail = ". No pude moverla, inténtalo de nuevo.";
        }
    }

    /// <summary>Deja la tarea donde está y no vuelve a avisar de ese choque.</summary>
    [RelayCommand]
    private void Keep()
    {
        if (_clash is null)
        {
            return;
        }

        var dismissed = Dismissed();
        dismissed.Add(Key(_clash));
        preferences.Set(DismissedKey, string.Join(';', dismissed));
        Build();
    }

    partial void OnCalendarEnabledChanged(bool value)
    {
        if (!_loading)
        {
            _ = ApplyCalendarAsync(value);
        }
    }

    private async Task ApplyCalendarAsync(bool enabled)
    {
        var granted = await calendarAccess.SetEnabledAsync(enabled);
        CalendarNote = enabled && !granted
            ? "Android no dio permiso para leer tu calendario. Puedes darlo en los ajustes del teléfono."
            : string.Empty;
        if (enabled && !granted)
        {
            _loading = true;
            CalendarEnabled = false;
            _loading = false;
        }

        await LoadAsync();
    }

    private Task SelectDayAsync(WeekStripDayViewModel day)
    {
        _selected = day.Date;
        Build();
        return Task.CompletedTask;
    }

    private void Build()
    {
        if (_agenda is null)
        {
            return;
        }

        var zone = TimeZoneInfo.Local;
        var dismissed = Dismissed();
        var open = _agenda.Clashes.Where(c => !dismissed.Contains(Key(c))).ToList();

        var month = _selected.ToString("MMMM", Formatting.Spanish);
        MonthText = char.ToUpper(month[0], Formatting.Spanish) + month[1..];
        YearText = _selected.Year.ToString(Formatting.Spanish);

        Days.Clear();
        foreach (var day in _agenda.Days)
        {
            var letter = day.Date.ToString("ddd", Formatting.Spanish).TrimEnd('.');
            Days.Add(new WeekStripDayViewModel(
                day.Date,
                day.IsToday ? "Hoy" : char.ToUpper(letter[0], Formatting.Spanish).ToString(),
                day.Date.Day.ToString(Formatting.Spanish),
                day.IsToday,
                day.TaskCount > 0,
                day.EventCount > 0,
                open.Any(c => DateOnly.FromDateTime(TimeZoneInfo.ConvertTime(c.TaskStart, zone).Date) == day.Date),
                SelectDayAsync)
            {
                IsSelected = day.Date == _selected,
            });
        }

        var selected = _agenda.Days.FirstOrDefault(d => d.Date == _selected) ?? _agenda.Days[0];
        var dayName = selected.Date.ToString("dddd", Formatting.Spanish);
        DayTitle = $"{char.ToUpper(dayName[0], Formatting.Spanish)}{dayName[1..]} {selected.Date.Day.ToString(Formatting.Spanish)}";
        DayCountText = CalendarEnabled
            ? $"{Formatting.Plural(selected.TaskCount, "tarea", "tareas")} · {selected.EventCount.ToString(Formatting.Spanish)} del calendario"
            : Formatting.Plural(selected.TaskCount, "tarea", "tareas");

        _clash = open.FirstOrDefault(c => DateOnly.FromDateTime(TimeZoneInfo.ConvertTime(c.TaskStart, zone).Date) == selected.Date);
        ShowClash(_clash, selected.Date);

        Rows.Clear();
        foreach (var item in selected.Items)
        {
            Rows.Add(Row(item));
        }

        if (_clash is { SuggestedStart: { } suggested })
        {
            var at = Rows.Count(r => r.Start <= suggested);
            Rows.Insert(at, AgendaRowViewModel.ForSuggestion(suggested, _clash.TaskTitle, MoveCommand));
        }

        IsEmpty = Rows.Count == 0;
        EmptyText = CalendarEnabled
            ? "Nada este día, ni en Nido ni en tu calendario."
            : "Nada este día.";
    }

    private void ShowClash(ScheduleClash? clash, DateOnly day)
    {
        HasClash = clash is not null;
        if (clash is null)
        {
            return;
        }

        var time = Formatting.Time(clash.TaskStart);
        ClashLead = $"{DayPhrase(day)} a las {time}, «{clash.EventTitle}» choca con ";
        ClashTask = clash.TaskTitle;
        if (clash.SuggestedStart is { } start)
        {
            var suggested = Formatting.Time(start);
            ClashTail = $". ¿La paso a las {suggested}? Tienes ese hueco libre.";
            MoveText = $"Mover a las {suggested}";
            CanMove = true;
        }
        else
        {
            ClashTail = ". Ese día no veo otro hueco libre.";
            MoveText = string.Empty;
            CanMove = false;
        }
    }

    private AgendaRowViewModel Row(AgendaItem item)
    {
        if (item.IsCalendar)
        {
            var when = item.AllDay
                ? "Todo el día"
                : $"{Formatting.Time(item.Start)} – {Formatting.Time(item.End)}";
            return AgendaRowViewModel.ForEvent(item.Start, item.AllDay ? "Todo el día" : Formatting.Time(item.Start), item.Title, $"{when} · Calendario");
        }

        var list = item.ListId is { } listId && _lists.TryGetValue(listId, out var found) ? found : null;
        var colors = CategoryPalette.For(list?.ColorHex);
        var parts = new List<string>();
        if (list is not null)
        {
            parts.Add(list.Name);
        }

        if (item.Repeat != TaskRepeat.None)
        {
            parts.Add(Formatting.Repeat(item.Repeat, item.Start));
        }

        return AgendaRowViewModel.ForTask(
            item.Start,
            Formatting.Time(item.Start),
            item.Title,
            string.Join(" · ", parts),
            colors.Pastel,
            colors.Deep,
            item.ClashesWith is null ? null : $"Choca · {Formatting.Time(item.Start)}");
    }

    private string DayPhrase(DateOnly day)
    {
        var today = Today();
        if (day == today)
        {
            return "Hoy";
        }

        if (day == today.AddDays(1))
        {
            return "Mañana";
        }

        return $"El {day.ToString("dddd", Formatting.Spanish)}";
    }

    private DateOnly Today() =>
        DateOnly.FromDateTime(TimeZoneInfo.ConvertTime(timeProvider.GetUtcNow(), TimeZoneInfo.Local).Date);

    private HashSet<string> Dismissed() =>
        [.. preferences.Get(DismissedKey, string.Empty).Split(';', StringSplitOptions.RemoveEmptyEntries)];

    private static string Key(ScheduleClash clash) =>
        $"{clash.TaskId:N}@{clash.TaskStart.ToUnixTimeSeconds().ToString(System.Globalization.CultureInfo.InvariantCulture)}";
}

/// <summary>Un día de la tira de la Semana: letra, número y puntos (Nido, calendario, choque).</summary>
public sealed partial class WeekStripDayViewModel(
    DateOnly date,
    string letter,
    string number,
    bool isToday,
    bool hasTasks,
    bool hasEvents,
    bool hasClash,
    Func<WeekStripDayViewModel, Task> onSelect) : ObservableObject
{
    public DateOnly Date { get; } = date;

    public string Letter { get; } = letter;

    public string Number { get; } = number;

    public bool IsToday { get; } = isToday;

    public bool HasTasks { get; } = hasTasks;

    public bool HasEvents { get; } = hasEvents;

    public bool HasClash { get; } = hasClash;

    [ObservableProperty]
    public partial bool IsSelected { get; set; }

    [RelayCommand]
    private Task SelectAsync() => onSelect(this);
}

/// <summary>Una fila del día en la Semana: tarea de Nido, evento del calendario o hueco sugerido.</summary>
public sealed class AgendaRowViewModel
{
    private AgendaRowViewModel(DateTimeOffset start, string timeText, string title)
    {
        Start = start;
        TimeText = timeText;
        Title = title;
    }

    public DateTimeOffset Start { get; }

    /// <summary>Columna de hora: "09:00" o "Todo el día".</summary>
    public string TimeText { get; }

    public string Title { get; }

    /// <summary>"09:00 – 10:00 · Calendario", "Casa · ↻ cada lunes"…</summary>
    public string Detail { get; private init; } = string.Empty;

    public bool HasDetail => Detail.Length > 0;

    public bool IsTask { get; private init; }

    public bool IsEvent { get; private init; }

    public bool IsSuggestion { get; private init; }

    /// <summary>"Choca · 11:00", o vacío si no choca.</summary>
    public string ClashText { get; private init; } = string.Empty;

    public bool IsClash => ClashText.Length > 0;

    public Color Background { get; private init; } = Colors.Transparent;

    public Color Ink { get; private init; } = Colors.Black;

    /// <summary>Al tocar el hueco sugerido, mueve la tarea ahí.</summary>
    public IAsyncRelayCommand? MoveCommand { get; private init; }

    public static AgendaRowViewModel ForTask(DateTimeOffset start, string time, string title, string detail, Color background, Color ink, string? clash) =>
        new(start, time, title)
        {
            IsTask = true,
            Detail = detail,
            Background = background,
            Ink = ink,
            ClashText = clash ?? string.Empty,
        };

    public static AgendaRowViewModel ForEvent(DateTimeOffset start, string time, string title, string detail) =>
        new(start, time, title) { IsEvent = true, Detail = detail };

    public static AgendaRowViewModel ForSuggestion(DateTimeOffset start, string taskTitle, IAsyncRelayCommand move) =>
        new(start, Formatting.Time(start), $"Hueco sugerido para {taskTitle}") { IsSuggestion = true, MoveCommand = move };
}
