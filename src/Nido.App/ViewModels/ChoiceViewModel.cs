using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;

namespace Nido.App.ViewModels;

/// <summary>Una opción seleccionable en forma de chip (tema, respuestas rápidas…).</summary>
public sealed partial class ChoiceViewModel(string key, string text, Func<ChoiceViewModel, Task> onSelect) : ObservableObject
{
    public string Key { get; } = key;

    public string Text { get; } = text;

    [ObservableProperty]
    public partial bool IsSelected { get; set; }

    [RelayCommand]
    private Task SelectAsync() => onSelect(this);
}
