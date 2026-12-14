using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;

namespace Nido.App.ViewModels;

/// <summary>Fila de tarea reutilizada en "Hoy" y en el detalle de una lista.</summary>
public sealed partial class TaskItemViewModel(Guid id, string title, string meta, Color accent, bool isDone, Func<TaskItemViewModel, Task> onToggle)
    : ObservableObject
{
    public Guid Id { get; } = id;

    public string Title { get; } = title;

    /// <summary>Línea secundaria: lista, hora o momento en que se hizo.</summary>
    public string Meta { get; } = meta;

    public bool HasMeta => Meta.Length > 0;

    /// <summary>Color de la lista (tinta de su familia): punto de la línea secundaria y check relleno.</summary>
    public Color Accent { get; } = accent;

    /// <summary>Columna de hora de la agenda: "09:30", "Ayer" o vacío.</summary>
    public string TimeText { get; init; } = string.Empty;

    /// <summary>Si la línea naranja "Ahora" va justo antes de esta tarea en la agenda.</summary>
    public bool ShowNowBefore { get; init; }

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(CheckFill))]
    public partial bool IsDone { get; set; } = isDone;

    /// <summary>Relleno del círculo de check: color de la lista si está hecha.</summary>
    public Color CheckFill => IsDone ? Accent : Colors.Transparent;

    [RelayCommand(AllowConcurrentExecutions = false)]
    private Task ToggleAsync() => onToggle(this);
}

/// <summary>Grupo con encabezado para CollectionView agrupado.</summary>
public sealed class TaskGroup(string title, IEnumerable<TaskItemViewModel> items) : List<TaskItemViewModel>(items)
{
    public string Title { get; } = title;
}

/// <summary>Día de la tira semanal de "Hoy". Al tocarlo se abre la Semana en ese día.</summary>
public sealed record WeekDayViewModel(string Letter, string Number, bool IsToday, bool HasTasks, System.Windows.Input.ICommand OpenCommand)
{
    public bool IsOtherDay => !IsToday;
}

/// <summary>Chip para filtrar la agenda por lista ("Todas · 7", "Compras"…).</summary>
public sealed partial class FilterChipViewModel(Guid? listId, string text, Color dot, Func<FilterChipViewModel, Task> onSelect)
    : ObservableObject
{
    /// <summary>Lista que filtra, o <c>null</c> para "Todas".</summary>
    public Guid? ListId { get; } = listId;

    public string Text { get; } = text;

    public Color Dot { get; } = dot;

    public bool HasDot => ListId is not null;

    [ObservableProperty]
    public partial bool IsSelected { get; set; }

    [RelayCommand]
    private Task SelectAsync() => onSelect(this);
}
