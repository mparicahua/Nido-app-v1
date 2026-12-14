using Microsoft.Extensions.Time.Testing;
using Nido.Core.Abstractions;
using Nido.Core.Entities;
using Nido.Core.UseCases.Reminders;
using Nido.Tests.Support;

namespace Nido.Tests.Core.UseCases;

public class SyncRemindersUseCaseTests
{
    private readonly InMemoryStore _store = new();
    private readonly FakeTimeProvider _clock = TestClock.Create();
    private readonly FakeReminderScheduler _scheduler = new();
    private readonly SyncRemindersUseCase _sync;

    public SyncRemindersUseCaseTests() => _sync = new SyncRemindersUseCase(_store, _store, _scheduler, _clock);

    [Fact]
    public async Task ProgramaSoloLasPendientesFuturas_EnOrden()
    {
        var compras = TaskList.Create(Guid.NewGuid(), "Compras", _clock.GetUtcNow());
        _store.Lists.Add(compras);
        var now = _clock.GetUtcNow();
        var tarde = TaskItem.Create(Guid.NewGuid(), "Dentista", now, dueAt: TestClock.LocalAt(1, 9));
        var pronto = TaskItem.Create(Guid.NewGuid(), "Pan", now, compras.Id, TestClock.LocalAt(0, 18));
        var atrasada = TaskItem.Create(Guid.NewGuid(), "Luz", now, dueAt: TestClock.LocalAt(-1, 9));
        var hecha = TaskItem.Create(Guid.NewGuid(), "Leche", now, dueAt: TestClock.LocalAt(0, 20));
        hecha.Complete(Guid.NewGuid(), now);
        var sinFecha = TaskItem.Create(Guid.NewGuid(), "Leer", now);
        var lejana = TaskItem.Create(Guid.NewGuid(), "Renovar DNI", now, dueAt: now + SyncRemindersUseCase.Horizon + TimeSpan.FromDays(1));
        _store.Tasks.AddRange([tarde, pronto, atrasada, hecha, sinFecha, lejana]);

        var reminders = await _sync.ExecuteAsync();

        Assert.Equal(
            [new Reminder(pronto.Id, "Pan", TestClock.LocalAt(0, 18), "Compras"), new Reminder(tarde.Id, "Dentista", TestClock.LocalAt(1, 9))],
            reminders);
        Assert.Equal(reminders, _scheduler.Scheduled);
    }

    [Fact]
    public async Task ApagadosCancelaTodo()
    {
        _store.Tasks.Add(TaskItem.Create(Guid.NewGuid(), "Pan", _clock.GetUtcNow(), dueAt: TestClock.LocalAt(0, 18)));
        _scheduler.Scheduled = [new Reminder(Guid.NewGuid(), "Vieja", TestClock.LocalAt(0, 12))];

        var reminders = await _sync.ExecuteAsync(enabled: false);

        Assert.Empty(reminders);
        Assert.Empty(_scheduler.Scheduled);
    }

    [Fact]
    public async Task NoProgramaMasDelLimite()
    {
        var now = _clock.GetUtcNow();
        for (var i = 1; i <= SyncRemindersUseCase.MaxReminders + 5; i++)
        {
            _store.Tasks.Add(TaskItem.Create(Guid.NewGuid(), $"T{i}", now, dueAt: now.AddHours(i)));
        }

        var reminders = await _sync.ExecuteAsync();

        Assert.Equal(SyncRemindersUseCase.MaxReminders, reminders.Count);
        Assert.Equal("T1", reminders[0].Title);
    }

    private sealed class FakeReminderScheduler : IReminderScheduler
    {
        public IReadOnlyList<Reminder> Scheduled { get; set; } = [];

        public Task ReplaceAllAsync(IReadOnlyList<Reminder> reminders, CancellationToken cancellationToken = default)
        {
            Scheduled = reminders;
            return Task.CompletedTask;
        }
    }
}
