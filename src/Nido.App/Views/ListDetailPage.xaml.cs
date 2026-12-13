using Nido.App.ViewModels;

namespace Nido.App.Views;

public partial class ListDetailPage : ContentPage
{
    private readonly ListDetailViewModel _viewModel;

    public ListDetailPage(ListDetailViewModel viewModel)
    {
        InitializeComponent();
        BindingContext = _viewModel = viewModel;
    }

    protected override async void OnAppearing()
    {
        base.OnAppearing();
        await _viewModel.LoadAsync();
    }
}
