using Nido.Core.Common;
using Nido.Core.Entities;
using Nido.Tests.Support;

namespace Nido.Tests.Core.Common;

/// <summary>Hoy es domingo 13 de diciembre de 2026, 10:00 (UTC−5).</summary>
public class TaskRepeatRulesTests
{
    private static readonly DateTimeOffset Now = TestClock.DefaultNow;

    private static DateTimeOffset Local(int year, int month, int day, int hour) =>
        new(year, month, day, hour, 0, 0, TestClock.Zone.BaseUtcOffset);

    [Fact]
    public void Diaria_PasaAlDiaSiguienteConLaMismaHora() =>
        Assert.Equal(TestClock.LocalAt(1, 8), TaskRepeatRules.NextDue(TestClock.LocalAt(0, 8), TaskRepeat.Daily, Now, TestClock.Zone));

    [Fact]
    public void Diaria_HechaAntesDeTiempo_PasaAMañana() =>
        Assert.Equal(TestClock.LocalAt(1, 18), TaskRepeatRules.NextDue(TestClock.LocalAt(0, 18), TaskRepeat.Daily, Now, TestClock.Zone));

    [Fact]
    public void DeLunesAViernes_SaltaElFinDeSemana() =>
        // Viernes 11 → lunes 14.
        Assert.Equal(TestClock.LocalAt(1, 9), TaskRepeatRules.NextDue(TestClock.LocalAt(-2, 9), TaskRepeat.Weekdays, Now, TestClock.Zone));

    [Fact]
    public void Semanal_Atrasada_CaeEnLaProximaQueNoPaso() =>
        // Domingo 6 a las 20:00 → hoy domingo 13 a las 20:00 (todavía no pasó).
        Assert.Equal(TestClock.LocalAt(0, 20), TaskRepeatRules.NextDue(TestClock.LocalAt(-7, 20), TaskRepeat.Weekly, Now, TestClock.Zone));

    [Fact]
    public void Mensual_ConservaElDiaDelMes_AunqueUnMesSeaMasCorto() =>
        // 31 de octubre → 30 de noviembre (ya pasó) → 31 de diciembre.
        Assert.Equal(Local(2026, 12, 31, 9), TaskRepeatRules.NextDue(Local(2026, 10, 31, 9), TaskRepeat.Monthly, Now, TestClock.Zone));

    [Fact]
    public void Mensual_El31DeEnero_CaeEl28DeFebrero()
    {
        var now = Local(2027, 1, 31, 12);
        Assert.Equal(Local(2027, 2, 28, 9), TaskRepeatRules.NextDue(Local(2027, 1, 31, 9), TaskRepeat.Monthly, now, TestClock.Zone));
    }

    [Fact]
    public void SinFecha_EmpiezaMañanaALasNueve() =>
        Assert.Equal(TestClock.LocalAt(1, 9), TaskRepeatRules.NextDue(null, TaskRepeat.Daily, Now, TestClock.Zone));

    [Fact]
    public void SinRepetir_NoTieneSiguiente() =>
        Assert.Throws<ArgumentOutOfRangeException>(() => TaskRepeatRules.NextDue(null, TaskRepeat.None, Now, TestClock.Zone));

    [Fact]
    public void Describe_DiceCadaCuanto()
    {
        Assert.Equal("todos los días", TaskRepeatRules.Describe(TaskRepeat.Daily, null, TestClock.Zone));
        Assert.Equal("de lunes a viernes", TaskRepeatRules.Describe(TaskRepeat.Weekdays, null, TestClock.Zone));
        Assert.Equal("cada lunes", TaskRepeatRules.Describe(TaskRepeat.Weekly, TestClock.LocalAt(1, 8), TestClock.Zone));
        Assert.Equal("cada semana", TaskRepeatRules.Describe(TaskRepeat.Weekly, null, TestClock.Zone));
        Assert.Equal("cada mes, el 5", TaskRepeatRules.Describe(TaskRepeat.Monthly, Local(2027, 1, 5, 9), TestClock.Zone));
    }
}
