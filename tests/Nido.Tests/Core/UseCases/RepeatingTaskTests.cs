using Microsoft.Extensions.Time.Testing;
using Nido.Core.Abstractions;
using Nido.Core.Entities;
using Nido.Core.UseCases.Assistant;
using Nido.Core.UseCases.Reminders;
using Nido.Core.UseCases.Tasks;
using Nido.Tests.Support;

namespace Nido.Tests.Core.UseCases;

public class RepeatingTaskTests
{
    private readonly InMemoryStore _store = new();
    private readonly FakeTimeProvider _clock = TestClock.Create();

    [Fact]
    public async Task CompletarUnaQueSeRepite_CreaLaSiguiente()
    {
        var list = Guid.NewGuid();
        var basura = TaskItem.Create(Guid.NewGuid(), "Sacar la basura", _clock.GetUtcNow(), list, TestClock.LocalAt(0, 8), repeat: TaskRepeat.Weekly);
        _store.Tasks.Add(basura);

        await new CompleteTaskUseCase(_store, _clock).ExecuteAsync(basura.Id);

        Assert.True(basura.IsDone);
        var next = Assert.Single(_store.Tasks, t => !t.IsDone);
        Assert.NotEqual(basura.Id, next.Id);
        Assert.Equal("Sacar la basura", next.Title);
        Assert.Equal(list, next.ListId);
        Assert.Equal(TestClock.LocalAt(7, 8), next.DueAt);
        Assert.Equal(TaskRepeat.Weekly, next.Repeat);
        Assert.Single(_store.Events);
    }

    [Fact]
    public async Task CompletarUnaQueNoSeRepite_NoCreaOtra()
    {
        var pan = TaskItem.Create(Guid.NewGuid(), "Pan", _clock.GetUtcNow(), dueAt: TestClock.LocalAt(0, 8));
        _store.Tasks.Add(pan);

        await new CompleteTaskUseCase(_store, _clock).ExecuteAsync(pan.Id);

        Assert.Single(_store.Tasks);
    }

    [Fact]
    public async Task LaPropuestaGuardaCadaCuantoSeRepite()
    {
        await new ApplyTaskProposalUseCase(_store, _store, _clock).ExecuteAsync(
            [new ProposedTask(ProposedTaskKind.Create, "Regar las plantas", Repeat: TaskRepeat.Daily)],
            EntitySource.Voice);

        Assert.Equal(TaskRepeat.Daily, Assert.Single(_store.Tasks).Repeat);
    }

    [Fact]
    public async Task MarcarlaHechaDesdeElAsistente_TambienCreaLaSiguiente()
    {
        var agua = TaskItem.Create(Guid.NewGuid(), "Pagar el agua", _clock.GetUtcNow(), dueAt: TestClock.LocalAt(-8, 9), repeat: TaskRepeat.Monthly);
        _store.Tasks.Add(agua);

        await new ApplyTaskProposalUseCase(_store, _store, _clock).ExecuteAsync(
            [new ProposedTask(ProposedTaskKind.CompleteExisting, agua.Title, agua.Id)],
            EntitySource.Voice);

        var next = Assert.Single(_store.Tasks, t => !t.IsDone);
        Assert.Equal(new DateTimeOffset(2027, 1, 5, 9, 0, 0, TestClock.Zone.BaseUtcOffset), next.DueAt);
    }

    [Fact]
    public async Task ResumenDeLaMañana_NombraLoDeHoyConSuHora()
    {
        _store.Tasks.Add(TaskItem.Create(Guid.NewGuid(), "Pagar el agua", _clock.GetUtcNow(), dueAt: TestClock.LocalAt(0, 17)));
        _store.Tasks.Add(TaskItem.Create(Guid.NewGuid(), "Llamar a Ana", _clock.GetUtcNow(), dueAt: TestClock.LocalAt(-1, 9)));
        _store.Tasks.Add(TaskItem.Create(Guid.NewGuid(), "Leer", _clock.GetUtcNow()));

        var summary = await new MorningSummaryUseCase(new GetTodayUseCase(_store, _clock), _clock).ExecuteAsync();

        Assert.Equal("Hoy tienes 2 tareas (1 atrasada)", summary.Title);
        Assert.Equal("Atrasada: Llamar a Ana · 17:00 Pagar el agua", summary.Text);
        Assert.Equal(["Atrasada: Llamar a Ana", "17:00 Pagar el agua"], summary.Lines);
    }

    [Fact]
    public async Task ResumenDeLaMañana_SinNadaProgramado()
    {
        var summary = await new MorningSummaryUseCase(new GetTodayUseCase(_store, _clock), _clock).ExecuteAsync();

        Assert.Equal("Hoy no tienes nada programado", summary.Title);
        Assert.Empty(summary.Lines);
    }
}
