using Nido.Core.Abstractions;
using Nido.Core.UseCases.Assistant;
using Nido.Tests.Support;

namespace Nido.Tests.Core.UseCases;

public class RuleBasedInterpreterTests
{
    private static readonly InterpretationContext Context =
        new(TestClock.DefaultNow, TestClock.Zone, ["Compras", "Casa", "Trabajo"]);

    private static readonly DateOnly Today = new(2026, 12, 13);

    private static UtteranceInterpretation Interpret(string text) => RuleBasedInterpreter.Interpret(text, Context);

    [Fact]
    public void AgregaVariosElementos_ALaListaExistente()
    {
        var result = Interpret("Agrega pan, leche y huevos a compras");

        Assert.Equal(AssistantIntent.CreateTasks, result.Intent);
        Assert.Equal(["Pan", "Leche", "Huevos"], result.Tasks.Select(t => t.Title));
        Assert.All(result.Tasks, t => Assert.Equal("Compras", t.ListName));
    }

    [Fact]
    public void ListaExplicita_SeTomaAunqueNoExista()
    {
        var result = Interpret("añade la leche a la lista del súper");

        Assert.Equal("Leche", Assert.Single(result.Tasks).Title);
        Assert.Equal("súper", result.Tasks[0].ListName);
    }

    [Fact]
    public void TengoQue_EsUnaSolaTareaConFecha()
    {
        var result = Interpret("Mañana tengo que llamar al dentista y pedir cita");

        Assert.Equal(AssistantIntent.CreateTasks, result.Intent);
        var task = Assert.Single(result.Tasks);
        Assert.Equal("Llamar al dentista y pedir cita", task.Title);
        Assert.Equal(Today.AddDays(1), task.DueDate);
        Assert.Null(task.ListName);
    }

    [Theory]
    [InlineData("recuérdame pagar la luz para pasado mañana", "Pagar la luz", 2)]
    [InlineData("oye Nido hay que regar las plantas hoy", "Regar las plantas", 0)]
    public void FechasRelativasAlFinal(string text, string title, int days)
    {
        var task = Assert.Single(Interpret(text).Tasks);

        Assert.Equal(title, task.Title);
        Assert.Equal(Today.AddDays(days), task.DueDate);
    }

    [Theory]
    [InlineData("ya compré aceite", "aceite")]
    [InlineData("Ya compré el aceite de oliva.", "aceite de oliva")]
    [InlineData("pagué la luz", "luz")]
    [InlineData("ya me tomé la pastilla", "pastilla")]
    [InlineData("hoy ya fumigué la casa", "casa")]
    public void FraseSinPregunta_RegistraLoHecho(string text, string done)
    {
        var result = Interpret(text);

        Assert.Equal(AssistantIntent.LogDone, result.Intent);
        Assert.Equal(done, Assert.Single(result.Tasks).Title);
    }

    [Fact]
    public void VariasCosasHechas()
    {
        var result = Interpret("ya compré el pan y la leche");

        Assert.Equal(AssistantIntent.LogDone, result.Intent);
        Assert.Equal(["pan", "leche"], result.Tasks.Select(t => t.Title));
    }

    [Theory]
    [InlineData("¿Ya compré aceite?")]
    [InlineData("ya compré aceite o no")]
    [InlineData("cuándo pagué la luz")]
    [InlineData("la última vez que regué las plantas")]
    public void Preguntas_SonDeHistorial(string text)
    {
        var result = Interpret(text);

        Assert.Equal(AssistantIntent.AskHistory, result.Intent);
        Assert.Empty(result.Tasks);
        Assert.False(string.IsNullOrEmpty(result.Query));
    }

    [Theory]
    [InlineData("Recuerda que las llaves están en el cajón azul", "Las llaves están en el cajón azul")]
    [InlineData("anota que el código del portón es 4821", "El código del portón es 4821")]
    [InlineData("Recuerda el wifi del depa es nido2026", "El wifi del depa es nido2026")]
    public void GuardaRecuerdos(string text, string memory)
    {
        var result = Interpret(text);

        Assert.Equal(AssistantIntent.SaveMemory, result.Intent);
        Assert.Equal(memory, result.Memory);
    }

    [Fact]
    public void BuscaRecuerdos()
    {
        var result = Interpret("¿Dónde dejé las llaves?");

        Assert.Equal(AssistantIntent.RecallMemory, result.Intent);
        Assert.Equal("llaves", result.Query);
    }

    [Theory]
    [InlineData("Cuéntame un chiste")]
    [InlineData("Vamos a la playa mañana")] // "playa" contiene "ya" pero no es la palabra "ya"
    [InlineData("ya")]
    [InlineData("   ")]
    public void FrasesDesconocidas(string text) =>
        Assert.Equal(AssistantIntent.Unknown, Interpret(text).Intent);

    // --- Pendientes, cambios y borrados ---

    [Theory]
    [InlineData("¿Qué tengo en compras?", "Compras")]
    [InlineData("que me falta en la casa", "Casa")]
    [InlineData("¿Qué tengo pendiente en la lista de trabajo para hoy?", "Trabajo")]
    public void QueTengoEnUnaLista(string text, string list)
    {
        var result = Interpret(text);

        Assert.Equal(AssistantIntent.QueryPending, result.Intent);
        Assert.Equal(list, result.ListName);
        Assert.Null(result.Day);
    }

    [Fact]
    public void QueTengoEnUnaListaQueNoExiste_DevuelveElNombre()
    {
        var result = Interpret("¿qué tengo en ferretería?");

        Assert.Equal(AssistantIntent.QueryPending, result.Intent);
        Assert.Equal("ferretería", result.ListName);
    }

    [Theory]
    [InlineData("¿Qué tengo hoy?", 0)]
    [InlineData("que tengo que hacer mañana", 1)]
    [InlineData("Qué tengo pasado mañana", 2)]
    public void QueTengoUnDia(string text, int days)
    {
        var result = Interpret(text);

        Assert.Equal(AssistantIntent.QueryPending, result.Intent);
        Assert.Equal(Today.AddDays(days), result.Day);
        Assert.Null(result.ListName);
    }

    [Theory]
    [InlineData("¿Qué me falta?")]
    [InlineData("mis pendientes")]
    public void QueMeFalta_EsTodoLoPendiente(string text)
    {
        var result = Interpret(text);

        Assert.Equal(AssistantIntent.QueryPending, result.Intent);
        Assert.Null(result.ListName);
        Assert.Null(result.Day);
    }

    [Fact]
    public void BorraVariasDeUnaLista()
    {
        var result = Interpret("quita el pan y los huevos de compras");

        Assert.Equal(AssistantIntent.DeleteTasks, result.Intent);
        Assert.Equal(["pan", "huevos"], result.Tasks.Select(t => t.Title));
        Assert.All(result.Tasks, t => Assert.Equal("Compras", t.ListName));
    }

    [Fact]
    public void BorraLaTareaDe()
    {
        var result = Interpret("Borra la tarea de llamar al dentista");

        Assert.Equal(AssistantIntent.DeleteTasks, result.Intent);
        Assert.Equal("llamar al dentista", Assert.Single(result.Tasks).Title);
    }

    [Fact]
    public void CambiaPor_RenombraLaTarea()
    {
        var result = Interpret("cambia pan por pan integral");

        Assert.Equal(AssistantIntent.EditTask, result.Intent);
        Assert.Equal("pan", result.Query);
        Assert.Equal("Pan integral", Assert.Single(result.Tasks).Title);
    }

    [Fact]
    public void MuevePara_CambiaLaFecha()
    {
        var result = Interpret("mueve el dentista para mañana");

        Assert.Equal(AssistantIntent.EditTask, result.Intent);
        Assert.Equal("dentista", result.Query);
        var change = Assert.Single(result.Tasks);
        Assert.Equal(string.Empty, change.Title);
        Assert.Equal(Today.AddDays(1), change.DueDate);
    }

    [Fact]
    public void PasaA_CambiaLaLista()
    {
        var result = Interpret("pasa la leche a casa");

        Assert.Equal(AssistantIntent.EditTask, result.Intent);
        Assert.Equal("leche", result.Query);
        Assert.Equal("Casa", Assert.Single(result.Tasks).ListName);
    }
}
