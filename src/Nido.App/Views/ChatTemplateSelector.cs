using Nido.App.ViewModels;

namespace Nido.App.Views;

/// <summary>Elige la burbuja del usuario o la de Nido según el autor del mensaje.</summary>
public sealed class ChatTemplateSelector : DataTemplateSelector
{
    public DataTemplate? UserTemplate { get; set; }

    public DataTemplate? NidoTemplate { get; set; }

    protected override DataTemplate OnSelectTemplate(object item, BindableObject container) =>
        (item is ChatMessage { IsUser: true } ? UserTemplate : NidoTemplate)
        ?? throw new InvalidOperationException("Faltan plantillas de chat.");
}
