using Nido.Core.Abstractions;
using Nido.Core.Entities;
using Nido.Core.UseCases.Assistant;
using Nido.Core.UseCases.History;
using Nido.Core.UseCases.Memories;
using Nido.Tests.Support;

namespace Nido.Tests.Core.UseCases;

public class RuleBasedAssistantTests
{
    private readonly InMemoryStore _store = new();
    private readonly Microsoft.Extensions.Time.Testing.FakeTimeProvider _clock = TestClock.Create();
    private readonly RuleBasedAssistant _assistant;

    public RuleBasedAssistantTests() =>
        _assistant = new RuleBasedAssistant(
            new AskLastCompletionUseCase(_store),
            new SaveMemoryUseCase(_store, _clock),
            new SearchMemoriesUseCase(_store),
            _clock);

    [Fact]
    public async Task AnswersHistoryQuestionWithRelativeDate()
    {
        var aceite = TaskItem.Create(Guid.NewGuid(), "Aceite de oliva", _clock.GetUtcNow().AddDays(-10));
        _store.Events.Add(aceite.Complete(Guid.NewGuid(), _clock.GetUtcNow().AddDays(-3)));

        var reply = await _assistant.ReplyAsync("¿Ya compré aceite?");

        Assert.Equal(AssistantIntent.AskHistory, reply.Intent);
        Assert.StartsWith("Sí. Marcaste «Aceite de oliva» como hecho hace 3 días", reply.Text, StringComparison.Ordinal);
    }

    [Fact]
    public async Task SaysWhenThereIsNoHistory()
    {
        var reply = await _assistant.ReplyAsync("¿Ya pagué la luz?");

        Assert.Equal("No encuentro «luz» en tu historial.", reply.Text);
    }

    [Fact]
    public async Task SavesAMemory()
    {
        var reply = await _assistant.ReplyAsync("Recuerda que las llaves están en el cajón azul");

        Assert.Equal(AssistantIntent.SaveMemory, reply.Intent);
        Assert.Equal("Las llaves están en el cajón azul", Assert.Single(_store.Notes).Content);
        Assert.Equal(EntitySource.Assistant, _store.Notes[0].Source);
    }

    [Fact]
    public async Task SavedMemory_KeepsTheChannelItCameFrom()
    {
        await _assistant.ReplyAsync("Anota que el código del portón es 4821", EntitySource.Voice);

        Assert.Equal(EntitySource.Voice, Assert.Single(_store.Notes).Source);
    }

    [Fact]
    public async Task RecallsAMemory()
    {
        _store.Notes.Add(MemoryNote.Create(Guid.NewGuid(), "Las llaves de repuesto están en el cajón azul", _clock.GetUtcNow()));

        var reply = await _assistant.ReplyAsync("¿Dónde dejé las llaves?");

        Assert.Equal(AssistantIntent.RecallMemory, reply.Intent);
        Assert.Equal("Me dijiste: «Las llaves de repuesto están en el cajón azul»", reply.Text);
    }

    [Theory]
    [InlineData("Cuéntame un chiste")]
    [InlineData("Vamos a la playa mañana")] // "playa" contiene "ya" pero no es la palabra "ya"
    public async Task FallsBackForUnknownMessages(string message)
    {
        var reply = await _assistant.ReplyAsync(message);

        Assert.Equal(AssistantIntent.Unknown, reply.Intent);
        Assert.Empty(_store.Notes);
    }
}
