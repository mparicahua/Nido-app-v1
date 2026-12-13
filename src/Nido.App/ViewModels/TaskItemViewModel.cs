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

    public Color Accent { get; } = accent;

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
