using Nido.Core.Common;
using Nido.Tests.Support;

namespace Nido.Tests.Core.Common;

public class TextNormalizerTests
{
    [Theory]
    [InlineData("Aceite", "aceite")]
    [InlineData("  ¿Compré   ACEITE de oliva? ", "¿compre aceite de oliva?")]
    [InlineData("Pingüino Ñandú", "pinguino ñandu")]
    [InlineData("Año 🛒 Café", "año 🛒 cafe")]
    [InlineData("", "")]
    [InlineData(null, "")]
    public void Normalize_LowercasesRemovesAccentsAndCollapsesSpaces(string? input, string expected) =>
        Assert.Equal(expected, TextNormalizer.Normalize(input));
}

public class QuestionTermExtractorTests
{
    [Theory]
    [InlineData("¿Ya compré aceite?", "aceite")]
    [InlineData("¿Cuándo fue la última vez que regué las plantas?", "plantas")]
    [InlineData("Oye Nido, ¿ya pagué la luz?", "luz")]
    [InlineData("aceite de oliva", "aceite oliva")]
    [InlineData("¿?", "")]
    public void Extract_ReturnsTheSubjectOfTheQuestion(string question, string expected) =>
        Assert.Equal(expected, QuestionTermExtractor.Extract(question));
}

public class RelativeTimeTests
{
    private static readonly DateTimeOffset Now = TestClock.DefaultNow;

    [Theory]
    [InlineData(0, "hoy")]
    [InlineData(1, "ayer")]
    [InlineData(3, "hace 3 días")]
    [InlineData(8, "hace una semana")]
    [InlineData(21, "hace 3 semanas")]
    [InlineData(45, "hace un mes")]
    [InlineData(100, "hace 3 meses")]
    [InlineData(400, "hace más de un año")]
    [InlineData(800, "hace 2 años")]
    public void Describe_UsesNaturalSpanish(int daysAgo, string expected) =>
        Assert.Equal(expected, RelativeTime.Describe(Now.AddDays(-daysAgo), Now, TestClock.Zone));

    [Fact]
    public void Describe_UsesLocalCalendarDays()
    {
        // 23:30 local de ayer frente a las 00:30 local de hoy: es "ayer" aunque haya pasado una hora.
        var now = TestClock.LocalAt(0, 0.5);
        var moment = TestClock.LocalAt(-1, 23.5);

        Assert.Equal("ayer", RelativeTime.Describe(moment, now, TestClock.Zone));
    }
}

public class IdGeneratorTests
{
    [Fact]
    public void NewId_IsVersion7AndTimeOrdered()
    {
        var clock = TestClock.Create();
        var first = IdGenerator.NewId(clock);
        clock.Advance(TimeSpan.FromMilliseconds(5));
        var second = IdGenerator.NewId(clock);

        Assert.Equal(7, first.Version);
        Assert.True(string.CompareOrdinal(first.ToString(), second.ToString()) < 0);
    }
}
