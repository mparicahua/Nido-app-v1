using Nido.App.ViewModels;

namespace Nido.App.Views;

public partial class ConfirmTasksPage : ContentPage
{
    private readonly ConfirmTasksViewModel _viewModel;

    public ConfirmTasksPage(ConfirmTasksViewModel viewModel)
    {
        InitializeComponent();
        BindingContext = _viewModel = viewModel;
    }

    protected override void OnDisappearing()
    {
        base.OnDisappearing();
        _viewModel.OnClosed();
    }
}
