using Nido.Core.Entities;
using Nido.Core.UseCases.Lists;
using Nido.Core.UseCases.Memories;
using Nido.Tests.Support;

namespace Nido.Tests.Core.UseCases;

public class ListAndMemoryUseCaseTests
{
    private readonly InMemoryStore _store = new();
    private readonly Microsoft.Extensions.Time.Testing.FakeTimeProvider _clock = TestClock.Create();

    [Fact]
    public async Task CreateList_AssignsIncreasingSortOrder()
    {
        var useCase = new CreateListUseCase(_store, _clock);

        var first = await useCase.ExecuteAsync(new CreateListCommand("Compras", "🛒"));
        var second = await useCase.ExecuteAsync(new CreateListCommand("Casa", "🏠"));

        Assert.Equal(0, first.SortOrder);
        Assert.Equal(1, second.SortOrder);
    }

    [Fact]
    public async Task CreateList_RejectsDuplicateNameIgnoringCaseAndAccents()
    {
        var useCase = new CreateListUseCase(_store, _clock);
        await useCase.ExecuteAsync(new CreateListCommand("Música"));

        await Assert.ThrowsAsync<DomainException>(() => useCase.ExecuteAsync(new CreateListCommand(" musica ")));
    }

    [Fact]
    public async Task ListsOverview_CountsPendingAndTotal()
    {
        var now = _clock.GetUtcNow();
        var compras = TaskList.Create(Guid.NewGuid(), "Compras", now);
        var vacia = TaskList.Create(Guid.NewGuid(), "Vacía", now, sortOrder: 1);
        _store.Lists.AddRange([compras, vacia]);
        _store.Tasks.Add(TaskItem.Create(Guid.NewGuid(), "Pan", now, compras.Id));
        var aceite = TaskItem.Create(Guid.NewGuid(), "Aceite", now, compras.Id);
        aceite.Complete(Guid.NewGuid(), now);
        _store.Tasks.Add(aceite);

        var overview = await new GetListsOverviewUseCase(_store, _store).ExecuteAsync();

        Assert.Collection(
            overview,
            s => Assert.Equal((compras, 1, 2, 1), (s.List, s.PendingCount, s.TotalCount, s.DoneCount)),
            s => Assert.Equal((vacia, 0, 0), (s.List, s.PendingCount, s.TotalCount)));
    }

    [Fact]
    public async Task ListDetail_PendingFirstThenMostRecentlyDone()
    {
        var now = _clock.GetUtcNow();
        var list = TaskList.Create(Guid.NewGuid(), "Compras", now);
        _store.Lists.Add(list);
        var listId = list.Id;
        var pendingOld = TaskItem.Create(Guid.NewGuid(), "A", now.AddHours(-3), listId);
        var pendingNew = TaskItem.Create(Guid.NewGuid(), "B", now.AddHours(-1), listId);
        var doneOld = TaskItem.Create(Guid.NewGuid(), "C", now.AddHours(-5), listId);
        doneOld.Complete(Guid.NewGuid(), now.AddHours(-2));
        var doneNew = TaskItem.Create(Guid.NewGuid(), "D", now.AddHours(-5), listId);
        doneNew.Complete(Guid.NewGuid(), now);
        _store.Tasks.AddRange([doneOld, pendingNew, doneNew, pendingOld]);

        var detail = await new GetListDetailUseCase(_store, _store).ExecuteAsync(listId);

        Assert.Same(list, detail.List);
        Assert.Equal([pendingOld, pendingNew, doneNew, doneOld], detail.Tasks);
        Assert.Equal(2, detail.PendingCount);
    }

    [Fact]
    public async Task ListDetail_UnknownListThrowsNotFound() =>
        await Assert.ThrowsAsync<Nido.Core.Common.NotFoundException>(() => new GetListDetailUseCase(_store, _store).ExecuteAsync(Guid.NewGuid()));

    [Fact]
    public async Task Memories_SaveAndSearchIgnoringAccents()
    {
        await new SaveMemoryUseCase(_store, _clock).ExecuteAsync("Las llaves están en el cajón azul");
        await new SaveMemoryUseCase(_store, _clock).ExecuteAsync("La talla de mamá es 37");

        var found = await new SearchMemoriesUseCase(_store).ExecuteAsync("CAJON");
        var recent = await new SearchMemoriesUseCase(_store).ExecuteAsync("  ");

        Assert.Equal("Las llaves están en el cajón azul", Assert.Single(found).Content);
        Assert.Equal(2, recent.Count);
    }
}
