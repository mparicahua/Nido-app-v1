using Microsoft.Extensions.Time.Testing;
using Nido.Core.Abstractions;
using Nido.Core.Entities;
using Nido.Core.UseCases.Assistant;
using Nido.Core.UseCases.Settings;
using Nido.Tests.Support;

namespace Nido.Tests.Core.UseCases;

public class ApplyTaskProposalUseCaseTests
{
    private readonly InMemoryStore _store = new();
    private readonly FakeTimeProvider _clock = TestClock.Create();
    private readonly ApplyTaskProposalUseCase _apply;

    public ApplyTaskProposalUseCaseTests() => _apply = new ApplyTaskProposalUseCase(_store, _store, _clock);

    [Fact]
    public async Task CreatesPendingTasksWithSourceListAndDueDate()
    {
        var list = TaskList.Create(Guid.NewGuid(), "Compras", _clock.GetUtcNow());
        _store.Lists.Add(list);
        var due = TestClock.LocalAt(1, 9);

        var result = await _apply.ExecuteAsync(
            [new ProposedTask(ProposedTaskKind.Create, "Pan", ListId: list.Id, DueAt: due), new ProposedTask(ProposedTaskKind.Create, "Leche")],
            EntitySource.Voice);

        Assert.Equal(new ProposalResult(2, 0, 0), result);
        Assert.Equal("Listo: guardé 2 tareas.", result.Summary);
        var pan = _store.Tasks.Single(t => t.Title == "Pan");
        Assert.Equal(list.Id, pan.ListId);
        Assert.Equal(due, pan.DueAt);
        Assert.Equal(EntitySource.Voice, pan.Source);
        Assert.False(pan.IsDone);
        Assert.Empty(_store.Events);
    }

    [Fact]
    public async Task CompletesExistingTaskAndWritesHistory()
    {
        var aceite = TaskItem.Create(Guid.NewGuid(), "Aceite de oliva", _clock.GetUtcNow().AddDays(-2));
        _store.Tasks.Add(aceite);

        var result = await _apply.ExecuteAsync(
            [new ProposedTask(ProposedTaskKind.CompleteExisting, aceite.Title, aceite.Id)],
            EntitySource.Voice);

        Assert.Equal("Listo: marqué 1 como hecha.", result.Summary);
        Assert.True(aceite.IsDone);
        var evt = Assert.Single(_store.Events);
        Assert.Equal(CompletionEventKind.Completed, evt.Kind);
        Assert.Equal(_clock.GetUtcNow(), evt.OccurredAt);
        Assert.Equal(EntitySource.Voice, evt.Source);
    }

    [Fact]
    public async Task LogsSomethingNewAsDoneToday()
    {
        var result = await _apply.ExecuteAsync([new ProposedTask(ProposedTaskKind.LogDoneNew, "Luz")], EntitySource.Assistant);

        Assert.Equal(new ProposalResult(0, 1, 0), result);
        var luz = Assert.Single(_store.Tasks);
        Assert.True(luz.IsDone);
        Assert.Equal(_clock.GetUtcNow(), luz.CompletedAt);
        Assert.Equal(luz.Id, Assert.Single(_store.Events).TaskId);
    }

    [Fact]
    public async Task SkipsTasksThatAreNoLongerPending()
    {
        var hecha = TaskItem.Create(Guid.NewGuid(), "Pan", _clock.GetUtcNow());
        hecha.Complete(Guid.NewGuid(), _clock.GetUtcNow());
        _store.Tasks.Add(hecha);

        var result = await _apply.ExecuteAsync(
            [
                new ProposedTask(ProposedTaskKind.CompleteExisting, "Pan", hecha.Id),
                new ProposedTask(ProposedTaskKind.CompleteExisting, "Borrada", Guid.NewGuid()),
                new ProposedTask(ProposedTaskKind.Create, "Leche"),
            ],
            EntitySource.Voice);

        Assert.Equal(new ProposalResult(1, 0, 2), result);
        Assert.Equal("Listo: guardé 1 tarea (2 ya no estaban pendientes).", result.Summary);
    }

    [Fact]
    public async Task DeletedList_TaskIsCreatedWithoutList()
    {
        var result = await _apply.ExecuteAsync([new ProposedTask(ProposedTaskKind.Create, "Pan", ListId: Guid.NewGuid())], EntitySource.Voice);

        Assert.Equal(1, result.Created);
        Assert.Null(Assert.Single(_store.Tasks).ListId);
    }

    [Fact]
    public void Summary_WhenNothingWasSaved() =>
        Assert.Equal("No guardé nada.", new ProposalResult(0, 0, 0).Summary);
}

public class ManageApiKeyUseCaseTests
{
    private readonly InMemoryApiKeyStore _store = new();
    private readonly ManageApiKeyUseCase _manage;

    public ManageApiKeyUseCaseTests() => _manage = new ManageApiKeyUseCase(_store);

    [Fact]
    public async Task WithoutKey_IsNotConfigured() =>
        Assert.Equal(ApiKeyStatus.None, await _manage.GetStatusAsync());

    [Fact]
    public async Task SavesTrimmedKey_AndShowsOnlyItsEnd()
    {
        var status = await _manage.SaveAsync("  AIzaSyFakeKeyForTests1234567890abQ9  ");

        Assert.Equal("AIzaSyFakeKeyForTests1234567890abQ9", _store.Key);
        Assert.Equal(ApiKeySource.User, status.Source);
        Assert.True(status.IsUserKey);
        Assert.Equal("••••abQ9", status.Hint);
    }

    [Theory]
    [InlineData("")]
    [InlineData("corta")]
    [InlineData("AIzaSy con espacios en medio 123456")]
    public async Task RejectsTextThatIsNotAKey(string text)
    {
        await Assert.ThrowsAsync<DomainException>(() => _manage.SaveAsync(text));
        Assert.Null(_store.Key);
    }

    [Fact]
    public async Task RemovesTheKey()
    {
        _store.Key = "AIzaSyFakeKeyForTests1234567890abQ9";

        var status = await _manage.RemoveAsync();

        Assert.False(status.IsConfigured);
        Assert.Null(_store.Key);
    }

    [Fact]
    public async Task BuildDefaultKey_IsUsedButCannotBeRemoved()
    {
        _store.BuildDefault = "AIzaSyBuildDefaultKeyFromCi000000XyZ1";

        var status = await _manage.GetStatusAsync();

        Assert.Equal(new ApiKeyStatus(ApiKeySource.BuildDefault, "••••XyZ1"), status);
        Assert.True(status.IsConfigured);
        Assert.False(status.IsUserKey);
    }

    [Fact]
    public async Task UserKey_WinsOverBuildDefault_AndRemovingItGoesBack()
    {
        _store.BuildDefault = "AIzaSyBuildDefaultKeyFromCi000000XyZ1";

        var saved = await _manage.SaveAsync("AIzaSyFakeKeyForTests1234567890abQ9");
        var removed = await _manage.RemoveAsync();

        Assert.Equal(new ApiKeyStatus(ApiKeySource.User, "••••abQ9"), saved);
        Assert.Equal(new ApiKeyStatus(ApiKeySource.BuildDefault, "••••XyZ1"), removed);
    }

    [Fact]
    public async Task CambiaTituloListaYFecha()
    {
        var compras = TaskList.Create(Guid.NewGuid(), "Compras", _clock.GetUtcNow());
        _store.Lists.Add(compras);
        var pan = TaskItem.Create(Guid.NewGuid(), "Pan", _clock.GetUtcNow().AddDays(-1));
        _store.Tasks.Add(pan);
        var due = TestClock.LocalAt(1, 9);

        var result = await _apply.ExecuteAsync(
            [new ProposedTask(ProposedTaskKind.Update, "Pan integral", pan.Id, compras.Id, "Compras", due, "Pan")],
            EntitySource.Assistant);

        Assert.Equal(new ProposalResult(0, 0, 0, Updated: 1), result);
        Assert.Equal("Listo: cambié 1 tarea.", result.Summary);
        Assert.Equal("Pan integral", pan.Title);
        Assert.Equal(compras.Id, pan.ListId);
        Assert.Equal(due, pan.DueAt);
    }

    [Fact]
    public async Task BorraConBorradoLogico_YSaltaLoQueYaNoExiste()
    {
        var pan = TaskItem.Create(Guid.NewGuid(), "Pan", _clock.GetUtcNow());
        _store.Tasks.Add(pan);

        var result = await _apply.ExecuteAsync(
            [new ProposedTask(ProposedTaskKind.Delete, "Pan", pan.Id), new ProposedTask(ProposedTaskKind.Delete, "Leche", Guid.NewGuid())],
            EntitySource.Assistant);

        Assert.Equal(new ProposalResult(0, 0, 1, Deleted: 1), result);
        Assert.Equal("Listo: borré 1 tarea (1 ya no estaba pendiente).", result.Summary);
        Assert.True(pan.IsDeleted);
    }
}
