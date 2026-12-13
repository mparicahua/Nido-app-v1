using Nido.App.ViewModels;

namespace Nido.App.Views;

public partial class TalkPage : ContentPage
{
    private readonly TalkViewModel _viewModel;

    public TalkPage(TalkViewModel viewModel)
    {
        InitializeComponent();
        BindingContext = _viewModel = viewModel;
    }

    protected override void OnDisappearing()
    {
        base.OnDisappearing();
        _viewModel.Cancel();
    }
}
