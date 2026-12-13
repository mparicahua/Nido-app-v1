namespace Nido.App.Services;

/// <summary>Navegación de Shell detrás de una interfaz para que los ViewModels no dependan de <see cref="Shell"/>.</summary>
public interface INavigationService
{
    Task GoToListAsync(Guid listId);
}

public sealed class ShellNavigationService : INavigationService
{
    public Task GoToListAsync(Guid listId) =>
        Shell.Current.GoToAsync(Routes.ListDetail, new ShellNavigationQueryParameters { ["id"] = listId });
}
