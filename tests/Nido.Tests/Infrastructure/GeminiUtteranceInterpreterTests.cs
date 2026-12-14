using System.Net;
using System.Text.Json;
using System.Text.Json.Nodes;
using Microsoft.Extensions.Logging.Abstractions;
using Nido.Core.Abstractions;
using Nido.Infrastructure.Assistant;
using Nido.Tests.Support;

namespace Nido.Tests.Infrastructure;

public class GeminiUtteranceInterpreterTests
{
    private const string FakeKey = "AIzaSyFakeKeyForTests1234567890abQ9";

    private static readonly InterpretationContext Context =
        new(TestClock.DefaultNow, TestClock.Zone, ["Compras", "Casa"]);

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
                ["finishReason"] = "STOP",
            }),
        }.ToJsonString();

    private GeminiUtteranceInterpreter Create(StubHttpHandler handler, TimeSpan? timeout = null) =>
        new(
            new HttpClient(handler),
            _keys,
            new GeminiOptions { Timeout = timeout ?? TimeSpan.FromSeconds(5) },
            NullLogger<GeminiUtteranceInterpreter>.Instance);

    [Fact]
    public async Task ParsesStructuredTasks()
    {
        var handler = StubHttpHandler.Returning(HttpStatusCode.OK, GeminiResponse("""
            {"intent":"create_tasks","tasks":[
              {"title":"Pan","list":"Compras","due_date":"2026-12-14","due_time":null},
              {"title":"Llamar al dentista","list":null,"due_date":"2026-12-18","due_time":"16:30"}
            ],"query":null,"memory":null}
            """));

        var result = await Create(handler).InterpretAsync("agrega pan a compras y el viernes a las 4 y media llamar al dentista", Context);

        Assert.Equal(InterpretationStatus.Interpreted, result.Status);
        var interpretation = result.Interpretation!;
        Assert.Equal(AssistantIntent.CreateTasks, interpretation.Intent);
        Assert.Equal(new InterpretedTask("Pan", "Compras", new DateOnly(2026, 12, 14)), interpretation.Tasks[0]);
        Assert.Equal(new InterpretedTask("Llamar al dentista", null, new DateOnly(2026, 12, 18), new TimeOnly(16, 30)), interpretation.Tasks[1]);
    }

    [Fact]
    public async Task SendsKeyInHeader_AndAskForJsonWithSchema()
    {
        var handler = StubHttpHandler.Returning(HttpStatusCode.OK, GeminiResponse("""{"intent":"unknown","tasks":[]}"""));

        await Create(handler).InterpretAsync("ya compré aceite", Context);

        var request = handler.LastRequest!;
        Assert.Equal(HttpMethod.Post, request.Method);
        Assert.Equal(
            "https://generativelanguage.googleapis.com/v1beta/models/gemini-flash-latest:generateContent",
            request.RequestUri!.ToString());
        Assert.Equal(FakeKey, Assert.Single(request.Headers.GetValues("x-goog-api-key")));
        Assert.DoesNotContain(FakeKey, request.RequestUri.ToString(), StringComparison.Ordinal);

        var body = JsonNode.Parse(handler.LastBody!)!;
        Assert.DoesNotContain(FakeKey, handler.LastBody!, StringComparison.Ordinal);
        Assert.Equal("ya compré aceite", body["contents"]![0]!["parts"]![0]!["text"]!.GetValue<string>());
        Assert.Equal("application/json", body["generationConfig"]!["responseMimeType"]!.GetValue<string>());
        Assert.Equal("OBJECT", body["generationConfig"]!["responseSchema"]!["type"]!.GetValue<string>());

        var instruction = body["systemInstruction"]!["parts"]![0]!["text"]!.GetValue<string>();
        Assert.Contains("\"Compras\", \"Casa\"", instruction, StringComparison.Ordinal);
        Assert.Contains("domingo 2026-12-13", instruction, StringComparison.Ordinal);
    }

    [Fact]
    public async Task UsesTheBuildDefaultKeyWhenTheUserHasNone()
    {
        _keys.Key = null;
        _keys.BuildDefault = "AIzaSyBuildDefaultKeyFromCi000000XyZ1";
        var handler = StubHttpHandler.Returning(HttpStatusCode.OK, GeminiResponse("""{"intent":"unknown","tasks":[]}"""));

        await Create(handler).InterpretAsync("hola", Context);

        Assert.Equal(_keys.BuildDefault, Assert.Single(handler.LastRequest!.Headers.GetValues("x-goog-api-key")));
    }

    [Fact]
    public async Task WithoutKey_DoesNotCallTheApi()
    {
        _keys.Key = null;
        var handler = StubHttpHandler.Returning(HttpStatusCode.OK, "{}");

        var result = await Create(handler).InterpretAsync("hola", Context);

        Assert.Equal(InterpretationStatus.NotConfigured, result.Status);
        Assert.Equal(0, handler.Calls);
    }

    [Theory]
    [InlineData(HttpStatusCode.BadRequest, """{"error":{"code":400,"message":"API key not valid.","status":"INVALID_ARGUMENT","details":[{"reason":"API_KEY_INVALID"}]}}""")]
    [InlineData(HttpStatusCode.Forbidden, """{"error":{"code":403,"status":"PERMISSION_DENIED"}}""")]
    public async Task RejectedKey_IsReported(HttpStatusCode status, string body)
    {
        var result = await Create(StubHttpHandler.Returning(status, body)).InterpretAsync("hola", Context);

        Assert.Equal(InterpretationStatus.InvalidKey, result.Status);
    }

    [Theory]
    [InlineData(HttpStatusCode.TooManyRequests, """{"error":{"code":429,"status":"RESOURCE_EXHAUSTED"}}""")]
    [InlineData(HttpStatusCode.InternalServerError, "")]
    [InlineData(HttpStatusCode.BadRequest, """{"error":{"code":400,"status":"INVALID_ARGUMENT"}}""")]
    [InlineData(HttpStatusCode.OK, "no es json")]
    [InlineData(HttpStatusCode.OK, """{"candidates":[]}""")]
    public async Task ServiceProblems_AreUnavailable(HttpStatusCode status, string body)
    {
        var result = await Create(StubHttpHandler.Returning(status, body)).InterpretAsync("hola", Context);

        Assert.Equal(InterpretationStatus.Unavailable, result.Status);
    }

    [Fact]
    public async Task NetworkError_IsUnavailable()
    {
        var handler = new StubHttpHandler((_, _) => throw new HttpRequestException("Sin conexión"));

        var result = await Create(handler).InterpretAsync("hola", Context);

        Assert.Equal(InterpretationStatus.Unavailable, result.Status);
    }

    [Fact]
    public async Task Timeout_IsUnavailable()
    {
        var handler = new StubHttpHandler(async (_, ct) =>
        {
            await Task.Delay(Timeout.Infinite, ct);
            return new HttpResponseMessage(HttpStatusCode.OK);
        });

        var result = await Create(handler, TimeSpan.FromMilliseconds(50)).InterpretAsync("hola", Context);

        Assert.Equal(InterpretationStatus.Unavailable, result.Status);
    }

    [Fact]
    public async Task CallerCancellation_Propagates()
    {
        using var cts = new CancellationTokenSource();
        var handler = new StubHttpHandler(async (_, ct) =>
        {
            await cts.CancelAsync();
            await Task.Delay(Timeout.Infinite, ct);
            return new HttpResponseMessage(HttpStatusCode.OK);
        });

        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => Create(handler).InterpretAsync("hola", Context, cts.Token));
    }
}

public class GeminiProtocolTests
{
    [Theory]
    [InlineData("log_done", AssistantIntent.LogDone)]
    [InlineData("ask_history", AssistantIntent.AskHistory)]
    [InlineData("save_memory", AssistantIntent.SaveMemory)]
    [InlineData("recall_memory", AssistantIntent.RecallMemory)]
    [InlineData("query_pending", AssistantIntent.QueryPending)]
    [InlineData("edit_task", AssistantIntent.EditTask)]
    [InlineData("delete_tasks", AssistantIntent.DeleteTasks)]
    [InlineData("chat", AssistantIntent.Chat)]
    [InlineData("unknown", AssistantIntent.Unknown)]
    public void ParsesEveryIntent(string name, AssistantIntent intent) =>
        Assert.Equal(intent, GeminiProtocol.ParseInterpretation($$"""{"intent":"{{name}}","tasks":[]}""")!.Intent);

    [Fact]
    public void ReadsQueryAndMemory()
    {
        var result = GeminiProtocol.ParseInterpretation("""{"intent":"ask_history","tasks":[],"query":" aceite ","memory":null}""")!;

        Assert.Equal("aceite", result.Query);
        Assert.Null(result.Memory);
    }

    [Fact]
    public void LeeListaYDiaDeUnaConsulta()
    {
        var result = GeminiProtocol.ParseInterpretation("""{"intent":"query_pending","tasks":[],"list":"Compras","day":"2026-12-14"}""")!;

        Assert.Equal("Compras", result.ListName);
        Assert.Equal(new DateOnly(2026, 12, 14), result.Day);
    }

    [Fact]
    public void AlCambiarUnaTarea_ElTituloVacioSignificaQueNoCambia()
    {
        var result = GeminiProtocol.ParseInterpretation("""
            {"intent":"edit_task","query":"dentista","tasks":[{"title":"","due_date":"2026-12-18","due_time":"10:00"}]}
            """)!;

        Assert.Equal("dentista", result.Query);
        Assert.Equal(new InterpretedTask(string.Empty, null, new DateOnly(2026, 12, 18), new TimeOnly(10, 0)), Assert.Single(result.Tasks));
    }

    [Fact]
    public void LeeLaRespuestaLibreYSusOpciones()
    {
        var result = GeminiProtocol.ParseInterpretation("""
            {"intent":"chat","tasks":[],"reply":"¡Hola! ¿Qué hacemos hoy?","options":["Ver mis pendientes"," ","Agregar algo",3,"a","b","c"]}
            """)!;

        Assert.Equal("¡Hola! ¿Qué hacemos hoy?", result.Reply);
        Assert.Equal(["Ver mis pendientes", "Agregar algo", "a", "b"], result.Options);
    }

    [Theory]
    [InlineData("""{"intent":"bailar","tasks":[]}""")]
    [InlineData("""{"tasks":[]}""")]
    [InlineData("""[1,2]""")]
    [InlineData("""{"intent":""")]
    public void InvalidJson_IsNull(string json) => Assert.Null(GeminiProtocol.ParseInterpretation(json));

    [Fact]
    public void IgnoresMalformedTasksAndDates()
    {
        var result = GeminiProtocol.ParseInterpretation("""
            {"intent":"create_tasks","tasks":[
              {"title":"  "},
              {"list":"Compras"},
              42,
              {"title":"Pan","due_date":"mañana","due_time":"25:99"}
            ]}
            """)!;

        var task = Assert.Single(result.Tasks);
        Assert.Equal(new InterpretedTask("Pan"), task);
    }

    [Fact]
    public void LimitsTheNumberOfTasks()
    {
        var tasks = string.Join(',', Enumerable.Range(1, 50).Select(i => $$"""{"title":"T{{i}}"}"""));

        var result = GeminiProtocol.ParseInterpretation($$"""{"intent":"create_tasks","tasks":[{{tasks}}]}""")!;

        Assert.Equal(GeminiProtocol.MaxTasks, result.Tasks.Count);
    }

    [Fact]
    public void SchemaListsEveryIntent()
    {
        var names = GeminiProtocol.ResponseSchema()["properties"]!["intent"]!["enum"]!.AsArray().Select(n => n!.GetValue<string>());

        Assert.Equal(
            ["create_tasks", "log_done", "ask_history", "save_memory", "recall_memory", "query_pending", "edit_task", "delete_tasks", "chat", "unknown"],
            names);
    }

    [Fact]
    public void RequestIsValidJson() =>
        JsonDocument.Parse(GeminiProtocol.BuildRequest("hola", new InterpretationContext(TestClock.DefaultNow, TestClock.Zone, [])).ToJsonString()).Dispose();

    [Fact]
    public void LaInstruccionIncluyeLaConversacionReciente()
    {
        var turns = new[] { new ConversationTurn("Agrega pan a compras", "Entendí una tarea: «Pan». ¿La guardo?", TestClock.DefaultNow) };
        var context = new InterpretationContext(TestClock.DefaultNow, TestClock.Zone, ["Compras"], turns);

        var instruction = GeminiProtocol.SystemInstruction(context);

        Assert.Contains("Conversación reciente", instruction, StringComparison.Ordinal);
        Assert.Contains("Usuario: Agrega pan a compras", instruction, StringComparison.Ordinal);
        Assert.DoesNotContain("Conversación reciente", GeminiProtocol.SystemInstruction(context with { RecentTurns = [] }), StringComparison.Ordinal);
    }
}
