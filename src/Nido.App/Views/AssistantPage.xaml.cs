using Nido.App.ViewModels;

namespace Nido.App.Views;

public partial class AssistantPage : ContentPage
{
    public AssistantPage(AssistantViewModel viewModel)
    {
        InitializeComponent();
        BindingContext = viewModel;
    }
}
