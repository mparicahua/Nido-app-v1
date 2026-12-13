using Nido.Core.Common;
using Nido.Core.Entities;
using Nido.Core.UseCases.Tasks;
using Nido.Tests.Support;

namespace Nido.Tests.Core.UseCases;

public class TaskUseCaseTests
{
    private readonly InMemoryStore _store = new();
    private readonly Microsoft.Extensions.Time.Testing.FakeTimeProvider _clock = TestClock.Create();

    [Fact]
    public async Task CreateTask_PersistsWithVersion7IdAndCurrentTime()
    {
        var useCase = new CreateTaskUseCase(_store, _store, _clock);

        var task = await useCase.ExecuteAsync(new CreateTaskCommand("Comprar pan", Source: EntitySource.Voice));

        Assert.Single(_store.Tasks);
        Assert.Equal(7, task.Id.Version);
        Assert.Equal(_clock.GetUtcNow(), task.CreatedAt);
        Assert.Equal(EntitySource.Voice, task.Source);
    }

    [Fact]
    public async Task CreateTask_InUnknownListThrowsNotFound()
    {
        var useCase = new CreateTaskUseCase(_store, _store, _clock);

        await Assert.ThrowsAsync<NotFoundException>(() => useCase.ExecuteAsync(new CreateTaskCommand("Pan", ListId: Guid.NewGuid())));
        Assert.Empty(_store.Tasks);
    }

    [Fact]
    public async Task CompleteTask_RecordsHistoryEvent()
    {
        var task = TaskItem.Create(Guid.NewGuid(), "Aceite", _clock.GetUtcNow());
        _store.Tasks.Add(task);
        _clock.Advance(TimeSpan.FromHours(1));

        var evt = await new CompleteTaskUseCase(_store, _clock).ExecuteAsync(task.Id);

        Assert.True(task.IsDone);
        Assert.Same(evt, Assert.Single(_store.Events));
        Assert.Equal(_clock.GetUtcNow(), evt.OccurredAt);
    }

    [Fact]
    public async Task CompleteTask_UnknownIdThrowsNotFound() =>
        await Assert.ThrowsAsync<NotFoundException>(() => new CompleteTaskUseCase(_store, _clock).ExecuteAsync(Guid.NewGuid()));

    [Fact]
    public async Task ReopenTask_RecordsReopenEvent()
    {
        var task = TaskItem.Create(Guid.NewGuid(), "Aceite", _clock.GetUtcNow());
        _store.Tasks.Add(task);
        await new CompleteTaskUseCase(_store, _clock).ExecuteAsync(task.Id);

        await new ReopenTaskUseCase(_store, _clock).ExecuteAsync(task.Id);

        Assert.False(task.IsDone);
        Assert.Equal([CompletionEventKind.Completed, CompletionEventKind.Reopened], _store.Events.Select(e => e.Kind));
    }

    [Fact]
    public async Task DeleteTask_IsSoftDelete()
    {
        var task = TaskItem.Create(Guid.NewGuid(), "Aceite", _clock.GetUtcNow());
        _store.Tasks.Add(task);

        await new DeleteTaskUseCase(_store, _clock).ExecuteAsync(task.Id);

        Assert.Contains(task, _store.Tasks);
        Assert.True(task.IsDeleted);
        Assert.Null(await _store.GetByIdAsync(task.Id));
    }

    [Fact]
    public async Task GetToday_SplitsOverdueTodayAnytimeAndCompleted()
    {
        var now = _clock.GetUtcNow();
        var overdue = Add("Filtro de agua", TestClock.LocalAt(-1, 19));
        var later = Add("Sacar la basura", TestClock.LocalAt(0, 21));
        var earlier = Add("Revisar PR", TestClock.LocalAt(0, 11));
        Add("Mañana", TestClock.LocalAt(1, 9));
        var anytime = Add("Leer", null);
        var done = Add("Vitamina D", TestClock.LocalAt(0, 9));
        done.Complete(Guid.NewGuid(), now);
        var doneYesterday = Add("Detergente", null);
        doneYesterday.Complete(Guid.NewGuid(), now.AddDays(-1));

        var today = await new GetTodayUseCase(_store, _clock).ExecuteAsync();

        Assert.Equal([overdue], today.Overdue);
        Assert.Equal([earlier, later], today.DueToday);
        Assert.Equal([anytime], today.Anytime);
        Assert.Equal([done], today.CompletedToday);
        Assert.Equal(3, today.PendingCount);
        Assert.Equal(0.25, today.Progress, precision: 3);
    }

    [Fact]
    public async Task GetToday_EmptyDayHasZeroProgress()
    {
        var today = await new GetTodayUseCase(_store, _clock).ExecuteAsync();

        Assert.Equal(0, today.TotalForToday);
        Assert.Equal(0, today.Progress);
    }

    [Fact]
    public async Task GetWeek_CuentaPendientesPorDiaDesdeHoy()
    {
        Add("Atrasada", TestClock.LocalAt(-1, 19));
        Add("Hoy temprano", TestClock.LocalAt(0, 8));
        Add("Hoy tarde", TestClock.LocalAt(0, 22));
        Add("Pasado mañana", TestClock.LocalAt(2, 9));
        Add("Fuera de la semana", TestClock.LocalAt(7, 9));
        var done = Add("Hecha", TestClock.LocalAt(1, 9));
        done.Complete(Guid.NewGuid(), _clock.GetUtcNow());

        var week = await new GetWeekUseCase(_store, _clock).ExecuteAsync();

        Assert.Equal(7, week.Count);
        Assert.True(week[0].IsToday);
        Assert.Equal(new DateOnly(2026, 12, 13), week[0].Date);
        Assert.Equal([2, 0, 1, 0, 0, 0, 0], week.Select(d => d.PendingCount));
    }

    private TaskItem Add(string title, DateTimeOffset? dueAt)
    {
        var task = TaskItem.Create(Guid.NewGuid(), title, _clock.GetUtcNow().AddDays(-2), dueAt: dueAt);
        _store.Tasks.Add(task);
        return task;
    }
}
