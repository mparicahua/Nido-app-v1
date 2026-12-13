namespace Nido.App.Controls;

/// <summary>Barra inferior propia (la de Shell no admite el micrófono central del diseño).</summary>
public partial class BottomNav : ContentView
{
    /// <summary>Ruta de la pestaña activa: <c>today</c>, <c>lists</c>, <c>assistant</c> o <c>profile</c>.</summary>
    public static readonly BindableProperty CurrentProperty = BindableProperty.Create(
        nameof(Current), typeof(string), typeof(BottomNav), string.Empty, propertyChanged: (b, _, _) => ((BottomNav)b).Highlight());

    public BottomNav()
    {
        InitializeComponent();
        Highlight();
    }

    public string Current
    {
        get => (string)GetValue(CurrentProperty);
        set => SetValue(CurrentProperty, value);
    }

    private void Highlight()
    {
        Paint(TodayIcon, TodayLabel, AppRoutes.Today);
        Paint(ListsIcon, ListsLabel, AppRoutes.Lists);
        Paint(AssistantIcon, AssistantLabel, AppRoutes.Assistant);
        Paint(ProfileIcon, ProfileLabel, AppRoutes.Profile);

        void Paint(Microsoft.Maui.Controls.Shapes.Path icon, Label label, string route)
        {
            var key = route == Current ? "NavActive" : "NavInactive";
            icon.SetDynamicResource(Microsoft.Maui.Controls.Shapes.Shape.StrokeProperty, key);
            label.SetDynamicResource(Label.TextColorProperty, key);
            label.FontFamily = route == Current ? "HankenSemiBold" : "HankenMedium";
        }
    }

    private Task GoAsync(string route) =>
        route == Current ? Task.CompletedTask : Shell.Current.GoToAsync($"//{route}");

    private async void OnTodayTapped(object? sender, TappedEventArgs e) => await GoAsync(AppRoutes.Today);

    private async void OnListsTapped(object? sender, TappedEventArgs e) => await GoAsync(AppRoutes.Lists);

    private async void OnTalkTapped(object? sender, TappedEventArgs e) => await GoAsync(AppRoutes.Talk);

    private async void OnAssistantTapped(object? sender, TappedEventArgs e) => await GoAsync(AppRoutes.Assistant);

    private async void OnProfileTapped(object? sender, TappedEventArgs e) => await GoAsync(AppRoutes.Profile);
}
