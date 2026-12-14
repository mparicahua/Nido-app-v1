using Microsoft.Extensions.Time.Testing;
using Nido.Core.Abstractions;
using Nido.Core.Entities;
using Nido.Core.UseCases.Capture;
using Nido.Tests.Support;

namespace Nido.Tests.Core.UseCases;

public class CaptureTasksUseCaseTests
{
    private readonly InMemoryStore _store = new();
    private readonly FakeTimeProvider _clock = TestClock.Create();
    private readonly FakeInterpreter _interpreter = new();
    private readonly FakeNoteReader _reader = new();
    private readonly TaskList _casa;
    private readonly CaptureTasksUseCase _capture;

    public CaptureTasksUseCaseTests()
    {
        _casa = TaskList.Create(Guid.NewGuid(), "Casa", _clock.GetUtcNow().AddDays(-30));
        _store.Lists.Add(_casa);
        _capture = new CaptureTasksUseCase(_interpreter, _reader, _store, _clock);
    }

    private static NoteImage Photo() => new(new byte[] { 1, 2, 3 }, "image/jpeg");

    [Fact]
    public async Task LaFotoDevuelveLasTareasConListaYFecha()
    {
        _reader.Next = new NoteReadResult(InterpretationStatus.Interpreted,
        [
            new InterpretedTask("pagar el recibo de luz", "casa", new DateOnly(2026, 12, 18)),
            new InterpretedTask("Cita con el dentista", null, new DateOnly(2026, 12, 21), new TimeOnly(10, 0)),
            new InterpretedTask("Comprar regalo para Ana"),
        ]);

        var result = await _capture.FromPhotoAsync(Photo());

        Assert.Equal(CaptureStatus.Found, result.Status);
        Assert.Equal(3, result.Items.Count);
        Assert.All(result.Items, i => Assert.Equal(ProposedTaskKind.Create, i.Kind));

        Assert.Equal("Pagar el recibo de luz", result.Items[0].Title);
        Assert.Equal(_casa.Id, result.Items[0].ListId);
        Assert.Equal(TestClock.LocalAt(5, 9), result.Items[0].DueAt);   // sin hora: 9:00
        Assert.Equal(TestClock.LocalAt(8, 10), result.Items[1].DueAt);
        Assert.Null(result.Items[2].DueAt);

        Assert.Single(_reader.Received);
    }

    [Fact]
    public async Task LaFotoSinClaveAvisaQueNecesitaGemini()
    {
        _reader.Next = NoteReadResult.NotConfigured;

        var result = await _capture.FromPhotoAsync(Photo());

        Assert.Equal(CaptureStatus.NeedsLanguageModel, result.Status);
        Assert.Empty(result.Items);
    }

    [Theory]
    [InlineData(InterpretationStatus.InvalidKey, CaptureStatus.InvalidKey)]
    [InlineData(InterpretationStatus.Unavailable, CaptureStatus.Unavailable)]
    public async Task LaFotoInformaPorQueNoSeLeyo(InterpretationStatus status, CaptureStatus expected)
    {
        _reader.Next = new NoteReadResult(status, []);

        var result = await _capture.FromPhotoAsync(Photo());

        Assert.Equal(expected, result.Status);
    }

    [Fact]
    public async Task SiGeminiFalla_PasaElMotivo()
    {
        _reader.Next = new NoteReadResult(InterpretationStatus.Unavailable, [], "Gemini no respondió en 30 s");

        var result = await _capture.FromPhotoAsync(Photo());

        Assert.Equal(CaptureStatus.Unavailable, result.Status);
        Assert.Equal("Gemini no respondió en 30 s", result.Detail);
    }

    [Fact]
    public async Task UnaFotoSinTareasNoEncuentraNada()
    {
        _reader.Next = new NoteReadResult(InterpretationStatus.Interpreted, []);

        var result = await _capture.FromPhotoAsync(Photo());

        Assert.Equal(CaptureStatus.NothingFound, result.Status);
    }

    [Fact]
    public async Task ElTextoUsaGeminiSiEntiendeTareas()
    {
        _interpreter.Next = InterpretationResult.Interpreted(new UtteranceInterpretation(
            AssistantIntent.CreateTasks,
            [new InterpretedTask("Pan"), new InterpretedTask("Leche")]));

        var result = await _capture.FromTextAsync("pan y leche");

        Assert.Equal(["Pan", "Leche"], result.Items.Select(i => i.Title));
    }

    [Fact]
    public async Task SinClaveCadaLineaEsUnaTareaSinVinetas()
    {
        var result = await _capture.FromTextAsync("""
            - pagar la luz
            • regar las plantas
            1. llamar a mamá

            2) sacar la basura
            """);

        Assert.Equal(CaptureStatus.Found, result.Status);
        Assert.Equal(["Pagar la luz", "Regar las plantas", "Llamar a mamá", "Sacar la basura"], result.Items.Select(i => i.Title));
    }

    [Fact]
    public async Task SinClaveUnaLineaQueLasReglasEntiendenUsaSuLista()
    {
        var result = await _capture.FromTextAsync("agrega pan y leche a casa");

        Assert.Equal(2, result.Items.Count);
        Assert.All(result.Items, i => Assert.Equal(_casa.Id, i.ListId));
    }

    [Fact]
    public async Task SiGeminiNoVeTareasSeUsanLasLineas()
    {
        _interpreter.Next = InterpretationResult.Interpreted(new UtteranceInterpretation(AssistantIntent.Chat, [], Reply: "¡Hola!"));

        var result = await _capture.FromTextAsync("llamar al plomero");

        Assert.Equal("Llamar al plomero", Assert.Single(result.Items).Title);
    }

    [Fact]
    public async Task ElTextoVacioNoEncuentraNada()
    {
        var result = await _capture.FromTextAsync("   ");

        Assert.Equal(CaptureStatus.NothingFound, result.Status);
        Assert.Empty(_interpreter.Received);
    }

    [Fact]
    public async Task SinClaveUnaLineaConDiaYHoraLosConserva()
    {
        var result = await _capture.FromTextAsync("pagar el agua el viernes a las 5");

        var item = Assert.Single(result.Items);
        Assert.Equal("Pagar el agua", item.Title);
        Assert.Equal(TestClock.LocalAt(5, 17), item.DueAt);
        Assert.Null(result.Detail);   // sin clave no es un fallo
    }

    [Fact]
    public async Task SiGeminiFallaConTexto_LeeLasLineasYDiceElMotivo()
    {
        _interpreter.Next = InterpretationResult.Failed("Gemini no respondió en 15 s");

        var result = await _capture.FromTextAsync("pagar el agua el viernes a las 5");

        Assert.Equal(CaptureStatus.Found, result.Status);
        Assert.Equal(TestClock.LocalAt(5, 17), Assert.Single(result.Items).DueAt);
        Assert.Equal("Gemini no respondió en 15 s", result.Detail);
    }
}
