using Nido.App.Views;

namespace Nido.App;

public partial class AppShell : Shell
{
    public AppShell()
    {
        InitializeComponent();
        Routing.RegisterRoute(AppRoutes.ListDetail, typeof(ListDetailPage));
        Routing.RegisterRoute(AppRoutes.ConfirmTasks, typeof(ConfirmTasksPage));
        Routing.RegisterRoute(AppRoutes.Week, typeof(WeekPage));
    }

    /// <summary>
    /// Última pantalla con barra inferior que se visitó (Hoy o Listas). La voz, el chat, Capturar y
    /// Perfil vuelven ahí al cerrarse.
    /// </summary>
    public static string LastTab { get; private set; } = AppRoutes.Today;

    protected override void OnNavigated(ShellNavigatedEventArgs args)
    {
        base.OnNavigated(args);

        var route = CurrentState?.Location?.OriginalString.Trim('/') ?? string.Empty;
        if (route is AppRoutes.Today or AppRoutes.Lists)
        {
            LastTab = route;
        }
    }
}

/// <summary>Rutas de navegación de Shell.</summary>
public static class AppRoutes
{
    public const string Today = "today";

    public const string Lists = "lists";

    public const string Talk = "talk";

    public const string Assistant = "assistant";

    public const string Capture = "capture";

    public const string Profile = "profile";

    public const string ListDetail = "list-detail";

    public const string ConfirmTasks = "confirm-tasks";

    public const string Week = "week";
}
