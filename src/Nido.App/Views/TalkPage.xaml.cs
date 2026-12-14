using Nido.App.Services;
using Nido.App.ViewModels;

namespace Nido.App.Views;

public partial class TalkPage : ContentPage
{
    private readonly TalkViewModel _viewModel;
    private readonly ThemeService _theme;

    public TalkPage(TalkViewModel viewModel, ThemeService theme)
    {
        InitializeComponent();
        BindingContext = _viewModel = viewModel;
        _theme = theme;
    }

    protected override async void OnAppearing()
    {
        base.OnAppearing();

        // La pantalla de voz es siempre oscura: iconos claros en la barra de estado.
#if ANDROID
        Nido.App.Theming.SystemBars.Apply(dark: true);
#endif
        await _viewModel.StartListeningAsync();
    }

    protected override void OnDisappearing()
    {
        base.OnDisappearing();
        _viewModel.Cancel();
        _theme.Apply();
    }
}
