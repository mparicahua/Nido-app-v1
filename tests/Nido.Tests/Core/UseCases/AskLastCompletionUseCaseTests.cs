using Nido.Core.Entities;
using Nido.Core.UseCases.History;
using Nido.Tests.Support;

namespace Nido.Tests.Core.UseCases;

/// <summary>El caso central de la memoria de Nido: "¿ya compré aceite?".</summary>
public class AskLastCompletionUseCaseTests
{
    private readonly InMemoryStore _store = new();
    private readonly DateTimeOffset _now = TestClock.DefaultNow;

    [Fact]
    public async Task NeverDone_WhenThereIsNoHistory()
    {
        var answer = await Ask("¿Ya compré aceite?");

        Assert.Equal(LastCompletionStatus.NeverDone, answer.Status);
        Assert.Equal("aceite", answer.Term);
        Assert.Null(answer.LastCompleted);
    }

    [Fact]
    public async Task Done_ReturnsTheMostRecentCompletion()
    {
        var aceite = TaskItem.Create(Guid.NewGuid(), "Aceite de oliva", _now.AddDays(-40));
        _store.Events.Add(aceite.Complete(Guid.NewGuid(), _now.AddDays(-34)));
        _store.Events.Add(aceite.Reopen(Guid.NewGuid(), _now.AddDays(-6)));
        _store.Events.Add(aceite.Complete(Guid.NewGuid(), _now.AddDays(-3)));

        var answer = await Ask("¿Ya compré aceite?");

        Assert.Equal(LastCompletionStatus.Done, answer.Status);
        Assert.Equal(_now.AddDays(-3), answer.LastCompleted!.OccurredAt);
        Assert.Equal("Aceite de oliva", answer.LastCompleted.TitleSnapshot);
    }

    [Fact]
    public async Task ReopenedSince_WhenItWasDoneButThenReopened()
    {
        var aceite = TaskItem.Create(Guid.NewGuid(), "Aceite", _now.AddDays(-10));
        _store.Events.Add(aceite.Complete(Guid.NewGuid(), _now.AddDays(-8)));
        _store.Events.Add(aceite.Reopen(Guid.NewGuid(), _now.AddDays(-1)));

        var answer = await Ask("aceite");

        Assert.Equal(LastCompletionStatus.ReopenedSince, answer.Status);
        Assert.Equal(_now.AddDays(-8), answer.LastCompleted!.OccurredAt);
        Assert.Equal(_now.AddDays(-1), answer.LastReopened!.OccurredAt);
    }

    [Fact]
    public async Task Done_WhenAnotherMatchingTaskWasCompletedAfterAReopen()
    {
        // Dos tareas distintas con "aceite": se reabrió la vieja, pero se compró otra después.
        var vieja = TaskItem.Create(Guid.NewGuid(), "Aceite", _now.AddDays(-10));
        _store.Events.Add(vieja.Complete(Guid.NewGuid(), _now.AddDays(-9)));
        _store.Events.Add(vieja.Reopen(Guid.NewGuid(), _now.AddDays(-5)));
        var nueva = TaskItem.Create(Guid.NewGuid(), "Aceite de girasol", _now.AddDays(-3));
        _store.Events.Add(nueva.Complete(Guid.NewGuid(), _now.AddDays(-2)));

        var answer = await Ask("¿ya compré aceite?");

        Assert.Equal(LastCompletionStatus.Done, answer.Status);
        Assert.Equal(nueva.Id, answer.LastCompleted!.TaskId);
    }

    [Fact]
    public async Task EmptyQuestion_ReturnsNeverDoneWithoutQuerying()
    {
        var answer = await Ask("¿ya compré?");

        Assert.Equal(LastCompletionStatus.NeverDone, answer.Status);
        Assert.Equal(string.Empty, answer.Term);
    }

    private Task<LastCompletionAnswer> Ask(string question) =>
        new AskLastCompletionUseCase(_store).ExecuteAsync(question);
}
