using System.Net;
using System.Text.Json.Nodes;
using Microsoft.Extensions.Logging.Abstractions;
using Nido.Core.Abstractions;
using Nido.Infrastructure.Assistant;
using Nido.Tests.Support;

namespace Nido.Tests.Infrastructure;

public class GeminiNoteReaderTests
{
    private const string FakeKey = "AIzaSyFakeKeyForTests1234567890abQ9";

    private static readonly InterpretationContext Context =
        new(TestClock.DefaultNow, TestClock.Zone, ["Compras", "Casa"]);

    private static readonly NoteImage Photo = new(new byte[] { 0xFF, 0xD8, 0xFF, 0x01 }, "image/jpeg");

    private readonly InMemoryApiKeyStore _keys = new() { Key = FakeKey };

    private static string GeminiResponse(string modelJson) =>
        new JsonObject
        {
            ["candidates"] = new JsonArray(new JsonObject
            {
                ["content"] = new JsonObject
                {
                    ["role"] = "model",
                    ["parts"] = new JsonArray(new JsonObject { ["text"] = modelJson }),
                },
            }),
        }.ToJsonString();

    private GeminiNoteReader Create(StubHttpHandler handler) =>
        new(new HttpClient(handler), _keys, new GeminiOptions(), NullLogger<GeminiNoteReader>.Instance);

    [Fact]
    public async Task EnviaLaFotoYLeeLasTareas()
    {
        var handler = StubHttpHandler.Returning(HttpStatusCode.OK, GeminiResponse("""
            {"intent":"create_tasks","tasks":[
              {"title":"Pagar el recibo de luz","list":"Casa","due_date":"2026-12-18","due_time":null},
              {"title":"Comprar regalo para Ana","list":null,"due_date":null,"due_time":null}
            ]}
            """));

        var result = await Create(handler).ReadAsync(Photo, Context);

        Assert.Equal(InterpretationStatus.Interpreted, result.Status);
        Assert.Equal(new InterpretedTask("Pagar el recibo de luz", "Casa", new DateOnly(2026, 12, 18)), result.Tasks[0]);
        Assert.Equal("Comprar regalo para Ana", result.Tasks[1].Title);

        // La clave va en la cabecera y la foto en base64 dentro del cuerpo, con su tipo.
        Assert.Equal(FakeKey, Assert.Single(handler.LastRequest!.Headers.GetValues("x-goog-api-key")));
        var body = JsonNode.Parse(handler.LastBody!)!;
        var image = body["contents"]![0]!["parts"]![0]!["inlineData"]!;
        Assert.Equal("image/jpeg", image["mimeType"]!.GetValue<string>());
        Assert.Equal(Convert.ToBase64String(Photo.Content.Span), image["data"]!.GetValue<string>());
        Assert.Contains("\"Casa\"", body["systemInstruction"]!["parts"]![0]!["text"]!.GetValue<string>(), StringComparison.Ordinal);
    }

    [Fact]
    public async Task SinClaveNoEnviaNada()
    {
        _keys.Key = null;
        var handler = StubHttpHandler.Returning(HttpStatusCode.OK, "{}");

        var result = await Create(handler).ReadAsync(Photo, Context);

        Assert.Equal(InterpretationStatus.NotConfigured, result.Status);
        Assert.Equal(0, handler.Calls);
    }

    [Fact]
    public async Task ClaveRechazada()
    {
        var handler = StubHttpHandler.Returning(HttpStatusCode.Forbidden, "{}");

        var result = await Create(handler).ReadAsync(Photo, Context);

        Assert.Equal(InterpretationStatus.InvalidKey, result.Status);
    }

    [Fact]
    public async Task UnaNotaSinTareasNoDevuelveNada()
    {
        var handler = StubHttpHandler.Returning(HttpStatusCode.OK, GeminiResponse("""{"intent":"unknown","tasks":[]}"""));

        var result = await Create(handler).ReadAsync(Photo, Context);

        Assert.Equal(InterpretationStatus.Interpreted, result.Status);
        Assert.Empty(result.Tasks);
    }

    [Fact]
    public async Task NoEnviaUnaFotoDemasiadoGrande()
    {
        var handler = StubHttpHandler.Returning(HttpStatusCode.OK, "{}");
        var big = new NoteImage(new byte[NoteImage.MaxBytes + 1], "image/jpeg");

        var result = await Create(handler).ReadAsync(big, Context);

        Assert.Equal(InterpretationStatus.Unavailable, result.Status);
        Assert.Equal(0, handler.Calls);
    }

    [Fact]
    public async Task UnErrorDelServicio_DiceQueRespondioGemini()
    {
        var handler = StubHttpHandler.Returning(
            HttpStatusCode.BadRequest,
            """{"error":{"code":400,"message":"Unsupported MIME type: image/jpg","status":"INVALID_ARGUMENT"}}""");

        var result = await Create(handler).ReadAsync(Photo, Context);

        Assert.Equal(InterpretationStatus.Unavailable, result.Status);
        Assert.Equal("Gemini respondió 400: Unsupported MIME type: image/jpg", result.Detail);
    }

    [Fact]
    public async Task UnaRespuestaSinTexto_DiceElMotivo()
    {
        var handler = StubHttpHandler.Returning(HttpStatusCode.OK, """{"candidates":[{"finishReason":"SAFETY"}]}""");

        var result = await Create(handler).ReadAsync(Photo, Context);

        Assert.Equal(InterpretationStatus.Unavailable, result.Status);
        Assert.Contains("SAFETY", result.Detail!, StringComparison.Ordinal);
    }
}
