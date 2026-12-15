using Nido.App.ViewModels;

namespace Nido.App.Views;

public partial class CapturePage : ContentPage
{
    private readonly CaptureViewModel _viewModel;

    public CapturePage(CaptureViewModel viewModel)
    {
        InitializeComponent();
        BindingContext = _viewModel = viewModel;
    }

    /// <summary>
    /// Al ir a otra pantalla (p. ej. Voz) se cierra el teclado: si queda abierto, la pantalla que
    /// sigue se arma con media ventana y el micrófono se enciende mientras el teclado se esconde.
    /// </summary>
    protected override void OnDisappearing()
    {
        base.OnDisappearing();
        if (DraftEditor.IsFocused)
        {
            DraftEditor.Unfocus();
        }
    }

    /// <summary>Atrás cierra Capturar como la ✕: vuelve a la pantalla de la que vino.</summary>
    protected override bool OnBackButtonPressed()
    {
        _viewModel.CloseCommand.Execute(null);
        return true;
    }
}
