using System.Collections.ObjectModel;
using Nido.App.ViewModels;
using Nido.Core.Abstractions;
using Nido.Core.UseCases.Assistant;

namespace Nido.App.Services;

/// <summary>
/// La conversación con Nido que ven las dos pantallas: lo que se dice por voz aparece en el chat y
/// lo que se escribe en el chat lo recuerda la voz. La memoria que usa el asistente para entender
/// referencias es <c>ConversationMemory</c> (Core); esta clase guarda lo que se muestra.
/// </summary>
/// <remarks>Singleton: hay una sola conversación en la app.</remarks>
public sealed class ConversationService(INavigationService navigation, TimeProvider timeProvider)
{
    public const string Greeting =
        "Hola, soy Nido. Háblame o escríbeme: agrego tareas, marco lo que ya hiciste, te cuento qué tienes pendiente y guardo lo que quieras recordar.";

    private ObservableCollection<ChatMessage>? _messages;

    /// <summary>Mensajes en orden; empieza con el saludo de Nido.</summary>
    public ObservableCollection<ChatMessage> Messages => _messages ??= [NidoMessage(Greeting)];

    /// <summary>Si un turno (de voz o escrito) está en curso, para no mezclar dos a la vez.</summary>
    public bool IsBusy { get; set; }

    public event EventHandler<ChatMessage>? MessageAdded;

    public ChatMessage AddUser(string text) => Add(new ChatMessage(text, true, Now()));

    public ChatMessage AddNido(string text, IReadOnlyList<ReplyBlock>? blocks = null) =>
        Add(new ChatMessage(text, false, Now(), blocks));

    /// <summary>Agrega casillas u opciones a un mensaje ya mostrado (la voz lee antes de tenerlas).</summary>
    public void AttachBlocks(ChatMessage message, IReadOnlyList<ReplyBlock>? blocks)
    {
        var index = Messages.IndexOf(message);
        if (blocks is { Count: > 0 } && index >= 0)
        {
            Messages[index] = message.WithBlocks(blocks);
        }
    }

    /// <summary>
    /// Abre "Entendí N tareas" para lo que propuso Nido y agrega a la conversación lo que se guardó.
    /// </summary>
    public async Task<ProposalResult?> ReviewAsync(TaskProposal proposal)
    {
        var saved = await navigation.ReviewProposalAsync(proposal);
        AddNido(saved?.Summary ?? "De acuerdo, no guardé nada.");
        return saved;
    }

    private ChatMessage Add(ChatMessage message)
    {
        Messages.Add(message);
        MessageAdded?.Invoke(this, message);
        return message;
    }

    private ChatMessage NidoMessage(string text) => new(text, false, Now());

    private string Now() => Formatting.Time(timeProvider.GetUtcNow());
}
