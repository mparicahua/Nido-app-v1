using System.Collections.Specialized;
using Microsoft.Extensions.Logging;
using Nido.App.ViewModels;

namespace Nido.App.Views;

public partial class AssistantPage : ContentPage
{
    private readonly AssistantViewModel _viewModel;
    private readonly ILogger<AssistantPage> _logger;
    private bool _visible;

    public AssistantPage(AssistantViewModel viewModel, ILogger<AssistantPage> logger)
    {
        InitializeComponent();
        BindingContext = _viewModel = viewModel;
        _logger = logger;
    }

    protected override async void OnAppearing()
    {
        base.OnAppearing();
        _visible = true;
        _viewModel.Messages.CollectionChanged += OnMessagesChanged;
        ScrollToLastSoon();
        await _viewModel.LoadAsync();
    }

    protected override void OnDisappearing()
    {
        base.OnDisappearing();
        _visible = false;
        _viewModel.Messages.CollectionChanged -= OnMessagesChanged;
    }

    private void OnMessagesChanged(object? sender, NotifyCollectionChangedEventArgs e)
    {
        if (e.Action == NotifyCollectionChangedAction.Add)
        {
            ScrollToLastSoon();
        }
    }

    /// <summary>
    /// Baja al último mensaje después de que la lista termine de dibujarse (nunca mientras se arma).
    /// </summary>
    private void ScrollToLastSoon() => Dispatcher.Dispatch(() =>
    {
        var count = _viewModel.Messages.Count;
        if (!_visible || count == 0)
        {
            return;
        }

        try
        {
            Chat.ScrollTo(count - 1, position: ScrollToPosition.End, animate: false);
        }
        catch (Exception ex)
        {
            _logger.LogWarning(ex, "No se pudo bajar al último mensaje del chat.");
        }
    });
}
