using Nido.Core.Abstractions;
using Nido.Core.Entities;
using Nido.Core.UseCases.History;
using Nido.Core.UseCases.Tasks;
using Nido.Infrastructure.Persistence.Records;
using Nido.Tests.Support;

namespace Nido.Tests.Infrastructure;

public sealed class SqliteRepositoryTests : IAsyncDisposable
{
    private readonly SqliteTestDatabase _db = new();

    private ITaskRepository Tasks => _db.Get<ITaskRepository>();

    private ITaskListRepository Lists => _db.Get<ITaskListRepository>();

    private ICompletionHistoryRepository History => _db.Get<ICompletionHistoryRepository>();

    private IMemoryNoteRepository Memories => _db.Get<IMemoryNoteRepository>();

    public ValueTask DisposeAsync() => _db.DisposeAsync();

    [Fact]
    public async Task Task_RoundTripsAllFields()
    {
        var now = _db.Clock.GetUtcNow();
        var list = TaskList.Create(Guid.CreateVersion7(), "Compras", now, "🛒", "#F2A65A");
        await Lists.AddAsync(list);
        var task = TaskItem.Create(Guid.CreateVersion7(), "Aceite de oliva", now, list.Id, now.AddDays(1), "Extra virgen", EntitySource.Voice);
        await Tasks.AddAsync(task);

        var loaded = await Tasks.GetByIdAsync(task.Id);

        Assert.NotNull(loaded);
        Assert.Equal(task.Id, loaded.Id);
        Assert.Equal("Aceite de oliva", loaded.Title);
        Assert.Equal("aceite de oliva", loaded.NormalizedTitle);
        Assert.Equal("Extra virgen", loaded.Notes);
        Assert.Equal(list.Id, loaded.ListId);
        Assert.Equal(now.AddDays(1), loaded.DueAt);
        Assert.Equal(EntitySource.Voice, loaded.Source);
        Assert.Equal(now, loaded.CreatedAt);
        Assert.Equal(now, loaded.UpdatedAt);
        Assert.Null(loaded.DeletedAt);
        Assert.Equal(list.Name, (await Lists.GetByIdAsync(list.Id))!.Name);
    }

    [Fact]
    public async Task Task_RoundTripsRepeat()
    {
        var task = TaskItem.Create(Guid.CreateVersion7(), "Sacar la basura", _db.Clock.GetUtcNow(), repeat: TaskRepeat.Weekdays);
        await Tasks.AddAsync(task);

        Assert.Equal(TaskRepeat.Weekdays, (await Tasks.GetByIdAsync(task.Id))!.Repeat);
    }

    [Fact]
    public async Task SoftDeletedTask_IsHiddenButRowIsKept()
    {
        var now = _db.Clock.GetUtcNow();
        var task = TaskItem.Create(Guid.CreateVersion7(), "Borrar", now);
        await Tasks.AddAsync(task);
        task.SoftDelete(now.AddMinutes(1));
        await Tasks.UpdateAsync(task);

        Assert.Null(await Tasks.GetByIdAsync(task.Id));

        var connection = await _db.Database.GetConnectionAsync();
        var row = await connection.FindAsync<TaskRecord>(task.Id);
        Assert.Equal(now.AddMinutes(1).ToUnixTimeMilliseconds(), row.DeletedAt);
    }

    [Fact]
    public async Task FindPendingByTitle_MatchesWithoutAccentsAndSkipsDoneAndDeleted()
    {
        var now = _db.Clock.GetUtcNow();
        var aceite = TaskItem.Create(Guid.CreateVersion7(), "Aceite de oliva", now);
        var hecho = TaskItem.Create(Guid.CreateVersion7(), "Aceite de coco", now);
        var borrado = TaskItem.Create(Guid.CreateVersion7(), "Aceite de girasol", now);
        var otro = TaskItem.Create(Guid.CreateVersion7(), "Café", now);
        foreach (var task in new[] { aceite, hecho, borrado, otro })
        {
            await Tasks.AddAsync(task);
        }

        await Tasks.UpdateWithEventAsync(hecho, hecho.Complete(Guid.CreateVersion7(), now));
        borrado.SoftDelete(now);
        await Tasks.UpdateAsync(borrado);

        var found = await Tasks.FindPendingByTitleAsync("aceite", 10);
        Assert.Equal(aceite.Id, Assert.Single(found).Id);
        Assert.Equal(otro.Id, Assert.Single(await Tasks.FindPendingByTitleAsync("cafe", 10)).Id);
        Assert.Empty(await Tasks.FindPendingByTitleAsync("100%", 10));
    }

    [Fact]
    public async Task AddWithEvent_InsertsTaskAndEventTogether()
    {
        var now = _db.Clock.GetUtcNow();
        var luz = TaskItem.Create(Guid.CreateVersion7(), "Luz", now, source: EntitySource.Voice);
        var evt = luz.Complete(Guid.CreateVersion7(), now, EntitySource.Voice);

        await Tasks.AddWithEventAsync(luz, evt);

        Assert.True((await Tasks.GetByIdAsync(luz.Id))!.IsDone);
        Assert.Equal(evt.Id, Assert.Single(await History.GetForTaskAsync(luz.Id)).Id);
    }

    [Fact]
    public async Task AddWithEvent_RollsBackTheTaskIfTheEventFails()
    {
        var now = _db.Clock.GetUtcNow();
        var first = TaskItem.Create(Guid.CreateVersion7(), "Luz", now);
        var evt = first.Complete(Guid.CreateVersion7(), now);
        await Tasks.AddWithEventAsync(first, evt);

        // Mismo id de evento: la segunda inserción falla y la tarea nueva no debe quedar.
        var second = TaskItem.Create(Guid.CreateVersion7(), "Agua", now);
        second.Complete(Guid.CreateVersion7(), now);
        await Assert.ThrowsAnyAsync<Exception>(() => Tasks.AddWithEventAsync(second, evt));

        Assert.Null(await Tasks.GetByIdAsync(second.Id));
    }

    [Fact]
    public async Task CompleteThroughUseCase_WritesTaskAndEventAtomically()
    {
        var task = TaskItem.Create(Guid.CreateVersion7(), "Aceite", _db.Clock.GetUtcNow());
        await Tasks.AddAsync(task);
        _db.Clock.Advance(TimeSpan.FromHours(2));

        await new CompleteTaskUseCase(Tasks, _db.Clock).ExecuteAsync(task.Id);

        var loaded = await Tasks.GetByIdAsync(task.Id);
        Assert.True(loaded!.IsDone);
        Assert.Equal(_db.Clock.GetUtcNow(), loaded.CompletedAt);
        var evt = Assert.Single(await History.GetForTaskAsync(task.Id));
        Assert.Equal(CompletionEventKind.Completed, evt.Kind);
    }

    [Fact]
    public async Task UpdateWithEvent_RollsBackTaskWhenEventInsertFails()
    {
        var now = _db.Clock.GetUtcNow();
        var task = TaskItem.Create(Guid.CreateVersion7(), "Aceite", now);
        await Tasks.AddAsync(task);
        var first = task.Complete(Guid.CreateVersion7(), now);
        await Tasks.UpdateWithEventAsync(task, first);
        task.Reopen(Guid.CreateVersion7(), now.AddMinutes(1));

        // Reusar el id del evento provoca una violación de clave primaria dentro de la transacción.
        await Assert.ThrowsAnyAsync<Exception>(() => Tasks.UpdateWithEventAsync(task, first));

        var loaded = await Tasks.GetByIdAsync(task.Id);
        Assert.True(loaded!.IsDone);
    }

    [Fact]
    public async Task AskLastCompletion_WorksEndToEndOnSqlite()
    {
        var now = _db.Clock.GetUtcNow();
        var task = TaskItem.Create(Guid.CreateVersion7(), "Aceite de Oliva", now.AddDays(-10));
        await Tasks.AddAsync(task);
        await Tasks.UpdateWithEventAsync(task, task.Complete(Guid.CreateVersion7(), now.AddDays(-3)));
        var otra = TaskItem.Create(Guid.CreateVersion7(), "Pan", now.AddDays(-10));
        await Tasks.AddAsync(otra);
        await Tasks.UpdateWithEventAsync(otra, otra.Complete(Guid.CreateVersion7(), now.AddDays(-1)));

        var answer = await new AskLastCompletionUseCase(History).ExecuteAsync("¿Ya compré ACEITE?");

        Assert.Equal(LastCompletionStatus.Done, answer.Status);
        Assert.Equal(now.AddDays(-3), answer.LastCompleted!.OccurredAt);
    }

    [Fact]
    public async Task FindByTitle_TreatsLikeWildcardsLiterally()
    {
        var now = _db.Clock.GetUtcNow();
        var task = TaskItem.Create(Guid.CreateVersion7(), "Descuento 100%", now);
        await Tasks.AddAsync(task);
        await Tasks.UpdateWithEventAsync(task, task.Complete(Guid.CreateVersion7(), now));
        var other = TaskItem.Create(Guid.CreateVersion7(), "Aceite", now);
        await Tasks.AddAsync(other);
        await Tasks.UpdateWithEventAsync(other, other.Complete(Guid.CreateVersion7(), now));

        Assert.Single(await History.FindByTitleAsync("100%", 10));
        Assert.Empty(await History.FindByTitleAsync("_", 10));
    }

    [Fact]
    public async Task QueriesForToday_FilterByStatusAndDates()
    {
        var now = _db.Clock.GetUtcNow();
        var due = TaskItem.Create(Guid.CreateVersion7(), "Vence", now, dueAt: now.AddHours(1));
        var future = TaskItem.Create(Guid.CreateVersion7(), "Futuro", now, dueAt: now.AddDays(3));
        var noDate = TaskItem.Create(Guid.CreateVersion7(), "Sin fecha", now);
        var done = TaskItem.Create(Guid.CreateVersion7(), "Hecha", now, dueAt: now.AddHours(1));
        foreach (var t in new[] { due, future, noDate, done })
        {
            await Tasks.AddAsync(t);
        }

        await Tasks.UpdateWithEventAsync(done, done.Complete(Guid.CreateVersion7(), now));

        Assert.Equal([due.Id], (await Tasks.GetPendingDueBeforeAsync(now.AddDays(1))).Select(t => t.Id));
        Assert.Equal([noDate.Id], (await Tasks.GetPendingWithoutDueDateAsync()).Select(t => t.Id));
        Assert.Equal([done.Id], (await Tasks.GetCompletedBetweenAsync(now.AddMinutes(-1), now.AddMinutes(1))).Select(t => t.Id));
    }

    [Fact]
    public async Task CountByList_GroupsPendingAndTotal()
    {
        var now = _db.Clock.GetUtcNow();
        var list = TaskList.Create(Guid.CreateVersion7(), "Compras", now);
        await Lists.AddAsync(list);
        var pan = TaskItem.Create(Guid.CreateVersion7(), "Pan", now, list.Id);
        var aceite = TaskItem.Create(Guid.CreateVersion7(), "Aceite", now, list.Id);
        await Tasks.AddAsync(pan);
        await Tasks.AddAsync(aceite);
        await Tasks.UpdateWithEventAsync(aceite, aceite.Complete(Guid.CreateVersion7(), now));

        var counts = await Tasks.CountByListAsync();

        Assert.Equal((1, 2), counts[list.Id]);
    }

    [Fact]
    public async Task Memories_SearchIsAccentInsensitive()
    {
        var now = _db.Clock.GetUtcNow();
        await Memories.AddAsync(MemoryNote.Create(Guid.CreateVersion7(), "Las llaves están en el cajón azul", now));
        await Memories.AddAsync(MemoryNote.Create(Guid.CreateVersion7(), "Talla de mamá: 37", now.AddMinutes(1)));

        var found = await Memories.SearchAsync("cajon", 10);
        var recent = await Memories.GetRecentAsync(10);

        Assert.Single(found);
        Assert.Equal("Talla de mamá: 37", recent[0].Content);
    }

    [Fact]
    public async Task EveryLocalWrite_MarksRowAsDirtyForSync()
    {
        var task = TaskItem.Create(Guid.CreateVersion7(), "Aceite", _db.Clock.GetUtcNow());
        await Tasks.AddAsync(task);

        var connection = await _db.Database.GetConnectionAsync();
        await connection.ExecuteAsync("UPDATE tasks SET is_dirty = 0;");
        task.Rename("Aceite de oliva", _db.Clock.GetUtcNow().AddMinutes(1));
        await Tasks.UpdateAsync(task);

        var dirty = await connection.ExecuteScalarAsync<int>("SELECT COUNT(*) FROM tasks WHERE is_dirty = 1;");
        Assert.Equal(1, dirty);
    }
}
