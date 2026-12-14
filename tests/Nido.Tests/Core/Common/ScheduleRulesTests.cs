using Nido.Core.Common;
using Nido.Tests.Support;

namespace Nido.Tests.Core.Common;

public class ScheduleRulesTests
{
    // Mañana (lunes 14 de diciembre), para que nada quede en el pasado.
    private static readonly DateOnly Day = new(2026, 12, 14);

    private static DateTimeOffset At(double hours) => TestClock.LocalAt(1, hours);

    [Theory]
    [InlineData(11, true)]
    [InlineData(11.5, true)]
    [InlineData(10.75, false)]
    [InlineData(12.5, false)]
    public void Choca_SiLaTareaEmpiezaDentroDelEvento(double taskHour, bool expected)
    {
        Assert.Equal(expected, ScheduleRules.Clashes(At(taskHour), At(11), At(12.5)));
    }

    [Fact]
    public void HuecosLibres_SonLoQueQuedaEntreLoOcupado()
    {
        var gaps = ScheduleRules.FreeGaps(At(7), At(22), [(At(11), At(12.5)), (At(9), At(10)), (At(9.5), At(10.5))]);

        Assert.Equal([(At(7), At(9)), (At(10.5), At(11)), (At(12.5), At(22))], gaps);
    }

    [Fact]
    public void Sugerencia_ElHuecoJustoAntesDelEvento()
    {
        // Como en el diseño: ocupado de 9 a 10 y la reunión de 11 a 12:30 → mover a las 10:00.
        var slot = ScheduleRules.SuggestSlot(Day, At(11), At(12.5), [(At(9), At(10))], TestClock.DefaultNow, TestClock.Zone);

        Assert.Equal(At(10), slot);
    }

    [Fact]
    public void Sugerencia_ComoMuchoUnaHoraAntes()
    {
        var slot = ScheduleRules.SuggestSlot(Day, At(15), At(16), [], TestClock.DefaultNow, TestClock.Zone);

        Assert.Equal(At(14), slot);
    }

    [Fact]
    public void Sugerencia_SiAntesNoHayHueco_ElPrimeroDespues()
    {
        var slot = ScheduleRules.SuggestSlot(Day, At(8), At(9), [(At(7), At(8))], TestClock.DefaultNow, TestClock.Zone);

        Assert.Equal(At(9), slot);
    }

    [Fact]
    public void Sugerencia_DiaLleno_NoHay()
    {
        var slot = ScheduleRules.SuggestSlot(Day, At(11), At(12), [(At(7), At(11)), (At(12), At(22))], TestClock.DefaultNow, TestClock.Zone);

        Assert.Null(slot);
    }

    [Fact]
    public void Sugerencia_NuncaEnElPasado()
    {
        // Hoy son las 10:00: el hueco de 7 a 11 ya pasó en parte, así que solo queda de 10:00 a 11:00.
        var today = new DateOnly(2026, 12, 13);
        var slot = ScheduleRules.SuggestSlot(today, TestClock.LocalAt(0, 11), TestClock.LocalAt(0, 12), [], TestClock.DefaultNow, TestClock.Zone);

        Assert.Equal(TestClock.LocalAt(0, 10), slot);
    }

    [Fact]
    public void Sugerencia_IgnoraHuecosDeMenosDeMediaHora()
    {
        var slot = ScheduleRules.SuggestSlot(Day, At(11), At(12), [(At(7), At(10.75))], TestClock.DefaultNow, TestClock.Zone);

        Assert.Equal(At(12), slot);
    }
}
