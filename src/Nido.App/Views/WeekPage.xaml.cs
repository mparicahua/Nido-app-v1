using Nido.App.ViewModels;

namespace Nido.App.Views;

public partial class WeekPage : ContentPage
{
    private readonly WeekViewModel _viewModel;

    public WeekPage(WeekViewModel viewModel)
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
