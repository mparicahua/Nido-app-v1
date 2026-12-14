using Nido.App.Controls;
using Nido.App.ViewModels;

namespace Nido.App.Views;

public partial class ListsPage : ContentPage
{
    private readonly ListsViewModel _viewModel;

    public ListsPage(ListsViewModel viewModel)
    {
        InitializeComponent();
        BindingContext = _viewModel = viewModel;
        SizeChanged += (_, _) => UpdateColumns();
    }

    /// <summary>Dos columnas de tarjetas en el teléfono y tres cuando hay ancho de tablet.</summary>
    private void UpdateColumns()
    {
        var span = ReadableWidth.ContentWidth(Width) >= ReadableWidth.TabletWidth ? 3 : 2;
        if (ListsLayout.Span != span)
        {
            ListsLayout.Span = span;
        }
    }

    protected override async void OnAppearing()
    {
        base.OnAppearing();
        await _viewModel.LoadAsync();
    }
}
