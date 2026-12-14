using Microsoft.Extensions.Time.Testing;
using Nido.Core.Abstractions;
using Nido.Core.Common;
using Nido.Core.Entities;
using Nido.Core.UseCases.Tasks;
using Nido.Core.UseCases.Week;
using Nido.Tests.Support;

namespace Nido.Tests.Core.UseCases;

public class WeekAgendaUseCaseTests
{
    private readonly InMemoryStore _store = new();
    private readonly FakeCalendarReader _calendar = new();
    private readonly FakeTimeProvider _clock = TestClock.Create();

    // Hoy es domingo 13; mañana empieza la semana del lunes 14 al domingo 20.
    private static readonly DateOnly NextMonday = new(2026, 12, 14);

    private GetWeekAgendaUseCase UseCase => new(_store, _calendar, _clock);

    private TaskItem AddTask(string title, DateTimeOffset dueAt)
    {
        var task = TaskItem.Create(Guid.NewGuid(), title, _clock.GetUtcNow(), dueAt: dueAt);
        _store.Tasks.Add(task);
        return task;
    }

    [Fact]
    public void LaSemanaEmpiezaElLunes()
    {
        Assert.Equal(new DateOnly(2026, 12, 7), GetWeekAgendaUseCase.WeekStartOf(new DateOnly(2026, 12, 13)));
        Assert.Equal(NextMonday, GetWeekAgendaUseCase.WeekStartOf(NextMonday));
        Assert.Equal(NextMonday, GetWeekAgendaUseCase.WeekStartOf(new DateOnly(2026, 12, 18)));
    }

    [Fact]
    public async Task JuntaTareasYEventosPorDia_EnOrden()
    {
        AddTask("Pagar el agua", TestClock.LocalAt(5, 17));
        AddTask("Fuera de la semana", TestClock.LocalAt(8, 9));
        _calendar.Events.Add(new CalendarEvent("Clase de AED", TestClock.LocalAt(5, 8), TestClock.LocalAt(5, 10)));
        _calendar.Events.Add(new CalendarEvent("Feriado", TestClock.LocalAt(5, 0), TestClock.LocalAt(6, 0), AllDay: true));

        var week = await UseCase.ExecuteAsync(new DateOnly(2026, 12, 16));

        Assert.Equal(NextMonday, week.WeekStart);
        Assert.Equal(7, week.Days.Count);
        Assert.Equal(new DateOnly(2026, 12, 20), week.Days[^1].Date);

        var friday = week.Days[4];
        Assert.Equal(["Feriado", "Clase de AED", "Pagar el agua"], friday.Items.Select(i => i.Title));
        Assert.Equal(1, friday.TaskCount);
        Assert.Equal(2, friday.EventCount);
        Assert.False(friday.HasClash);
        Assert.DoesNotContain(week.Days.SelectMany(d => d.Items), i => i.Title == "Fuera de la semana");
    }

    [Fact]
    public async Task DetectaElChoque_YProponeUnHueco()
    {
        var hoja = AddTask("Imprimir la hoja", TestClock.LocalAt(5, 11));
        _calendar.Events.Add(new CalendarEvent("Reunión de equipo", TestClock.LocalAt(5, 11), TestClock.LocalAt(5, 12.5)));
        _calendar.Events.Add(new CalendarEvent("Clase", TestClock.LocalAt(5, 9), TestClock.LocalAt(5, 10)));

        var week = await UseCase.ExecuteAsync(NextMonday);

        var clash = Assert.Single(week.Clashes);
        Assert.Equal(hoja.Id, clash.TaskId);
        Assert.Equal("Reunión de equipo", clash.EventTitle);
        Assert.Equal(TestClock.LocalAt(5, 10), clash.SuggestedStart);
        Assert.True(week.Days[4].HasClash);
        Assert.Equal("Reunión de equipo", week.Days[4].Items.Single(i => i.TaskId == hoja.Id).ClashesWith);
    }

    [Fact]
    public async Task LaSugerenciaEvitaOtrasTareasDelDia()
    {
        AddTask("Llamar al banco", TestClock.LocalAt(5, 10));
        AddTask("Imprimir la hoja", TestClock.LocalAt(5, 11));
        _calendar.Events.Add(new CalendarEvent("Reunión", TestClock.LocalAt(5, 11), TestClock.LocalAt(5, 12)));

        var week = await UseCase.ExecuteAsync(NextMonday);

        // De 10:00 a 10:30 está la llamada: el hueco antes de la reunión es de 10:30 a 11:00.
        Assert.Equal(TestClock.LocalAt(5, 10.5), Assert.Single(week.Clashes).SuggestedStart);
    }

    [Fact]
    public async Task UnEventoDeTodoElDia_NoChoca()
    {
        AddTask("Pagar el agua", TestClock.LocalAt(5, 17));
        _calendar.Events.Add(new CalendarEvent("Feriado", TestClock.LocalAt(5, 0), TestClock.LocalAt(6, 0), AllDay: true));

        var week = await UseCase.ExecuteAsync(NextMonday);

        Assert.Empty(week.Clashes);
    }

    [Fact]
    public async Task UnChoqueQueYaPaso_SeMarcaPeroNoSeProponeMover()
    {
        AddTask("Desayuno", TestClock.LocalAt(0, 8));
        _calendar.Events.Add(new CalendarEvent("Misa", TestClock.LocalAt(0, 7.5), TestClock.LocalAt(0, 9)));

        var week = await UseCase.ExecuteAsync(new DateOnly(2026, 12, 13));

        Assert.Empty(week.Clashes);
        Assert.True(week.Days[6].HasClash);
        Assert.True(week.Days[6].IsToday);
    }

    [Fact]
    public async Task SinCalendario_NoLoLee()
    {
        AddTask("Pagar el agua", TestClock.LocalAt(5, 17));
        _calendar.Events.Add(new CalendarEvent("Clase", TestClock.LocalAt(5, 17), TestClock.LocalAt(5, 18)));

        var week = await UseCase.ExecuteAsync(NextMonday, includeCalendar: false);

        Assert.Equal(0, _calendar.Calls);
        Assert.Empty(week.Clashes);
        Assert.Equal(0, week.Days[4].EventCount);
    }

    [Fact]
    public async Task Reprogramar_CambiaLaHora()
    {
        var hoja = AddTask("Imprimir la hoja", TestClock.LocalAt(5, 11));

        await new RescheduleTaskUseCase(_store, _clock).ExecuteAsync(hoja.Id, TestClock.LocalAt(5, 10));

        Assert.Equal(TestClock.LocalAt(5, 10), _store.Tasks.Single().DueAt);
    }

    [Fact]
    public async Task Reprogramar_UnaQueNoExiste_Falla()
    {
        await Assert.ThrowsAsync<NotFoundException>(() => new RescheduleTaskUseCase(_store, _clock).ExecuteAsync(Guid.NewGuid(), null));
    }
}
