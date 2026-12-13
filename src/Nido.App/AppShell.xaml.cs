using Nido.App.Views;

namespace Nido.App;

public partial class AppShell : Shell
{
    public AppShell()
    {
        InitializeComponent();
        Routing.RegisterRoute(Routes.ListDetail, typeof(ListDetailPage));
        Routing.RegisterRoute(Routes.Settings, typeof(SettingsPage));
        Routing.RegisterRoute(Routes.ConfirmTasks, typeof(ConfirmTasksPage));
    }
}

/// <summary>Rutas de navegación fuera de la barra inferior.</summary>
public static class Routes
{
    public const string ListDetail = "list-detail";

    public const string Settings = "settings";

    public const string ConfirmTasks = "confirm-tasks";
}
