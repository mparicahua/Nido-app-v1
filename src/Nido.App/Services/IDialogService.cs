namespace Nido.App.Services;

/// <summary>Diálogos del sistema detrás de una interfaz para que los ViewModels no dependan de páginas.</summary>
public interface IDialogService
{
    Task<string?> PromptAsync(string title, string message, string placeholder);

    Task AlertAsync(string title, string message);
}

public sealed class ShellDialogService : IDialogService
{
    public Task<string?> PromptAsync(string title, string message, string placeholder) =>
        Shell.Current.DisplayPromptAsync(title, message, "Crear", "Cancelar", placeholder, maxLength: 60);

    public Task AlertAsync(string title, string message) =>
        Shell.Current.DisplayAlertAsync(title, message, "Entendido");
}
