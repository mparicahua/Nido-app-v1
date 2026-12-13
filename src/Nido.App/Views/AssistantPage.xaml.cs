using Nido.App.ViewModels;

namespace Nido.App.Views;

public partial class AssistantPage : ContentPage
{
    private readonly AssistantViewModel _viewModel;

    public AssistantPage(AssistantViewModel viewModel)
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
