using System.Net;
using System.Text;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using Nido.Api;

namespace Nido.Tests.Api;

public sealed class GeminiProxyTests : IDisposable
{
    private const string Token = "token-de-prueba";
    private const string ServerKey = "clave-del-servidor";
    private const string Target = "gemini-flash-latest:generateContent";

    private readonly FakeGemini _gemini = new();
    private readonly NidoApiOptions _options = new() { AccessToken = Token, GeminiApiKey = ServerKey };

    public void Dispose()
    {
        _gemini.Dispose();
        GC.SuppressFinalize(this);
    }

    [Fact]
    public async Task ConElTokenBueno_ReenviaConLaClaveDelServidor()
    {
        _gemini.Respond(HttpStatusCode.OK, """{"candidates":[]}""");

        var (status, body) = await SendAsync(Token, """{"contents":[]}""");

        Assert.Equal(200, status);
        Assert.Equal("""{"candidates":[]}""", body);
        var sent = Assert.Single(_gemini.Requests);
        Assert.Equal("https://generativelanguage.googleapis.com/v1beta/models/gemini-flash-latest:generateContent", sent.Uri.ToString());
        Assert.Equal(ServerKey, sent.Key);
        Assert.Equal("""{"contents":[]}""", sent.Body);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("otro-token")]
    public async Task SinTokenOConUnoMalo_401ConElFormatoDeGemini(string? token)
    {
        var (status, body) = await SendAsync(token, "{}");

        Assert.Equal(401, status);
        Assert.Contains("\"status\":\"UNAUTHENTICATED\"", body, StringComparison.Ordinal);
        Assert.Empty(_gemini.Requests);
    }

    [Fact]
    public async Task SinClaveEnElServidor_503()
    {
        _options.GeminiApiKey = string.Empty;

        var (status, _) = await SendAsync(Token, "{}");

        Assert.Equal(503, status);
        Assert.Empty(_gemini.Requests);
    }

    [Fact]
    public async Task UnModeloNoPermitido_400()
    {
        var (status, body) = await SendAsync(Token, "{}", "gemini-ultra:generateContent");

        Assert.Equal(400, status);
        Assert.Contains("gemini-ultra", body, StringComparison.Ordinal);
        Assert.Empty(_gemini.Requests);
    }

    [Fact]
    public async Task LosModelosSeConfiguran()
    {
        _options.AllowedModels.Add("gemini-2.5-pro");
        _gemini.Respond(HttpStatusCode.OK, "{}");

        Assert.Equal(200, (await SendAsync(Token, "{}", "gemini-2.5-pro:generateContent")).Status);
        Assert.Equal(400, (await SendAsync(Token, "{}", Target)).Status);
    }

    [Fact]
    public async Task OtraAccion_404()
    {
        var (status, _) = await SendAsync(Token, "{}", "gemini-flash-latest:countTokens");

        Assert.Equal(404, status);
    }

    [Fact]
    public async Task UnErrorDeGemini_PasaTalCual()
    {
        _gemini.Respond(HttpStatusCode.TooManyRequests, """{"error":{"code":429,"message":"Cuota","status":"RESOURCE_EXHAUSTED"}}""");

        var (status, body) = await SendAsync(Token, "{}");

        Assert.Equal(429, status);
        Assert.Contains("RESOURCE_EXHAUSTED", body, StringComparison.Ordinal);
    }

    [Fact]
    public async Task SiGeminiRechazaLaClaveDelServidor_502YNo401()
    {
        // Un 401 haría creer a la app que su token está mal.
        _gemini.Respond(HttpStatusCode.BadRequest, """{"error":{"code":400,"message":"API key not valid","status":"INVALID_ARGUMENT","details":[{"reason":"API_KEY_INVALID"}]}}""");

        var (status, _) = await SendAsync(Token, "{}");

        Assert.Equal(502, status);
    }

    [Fact]
    public async Task SinConexionConGemini_502()
    {
        _gemini.Fail();

        var (status, _) = await SendAsync(Token, "{}");

        Assert.Equal(502, status);
    }

    [Fact]
    public void ElTokenSeComparaCompleto()
    {
        Assert.True(GeminiProxy.IsAuthorized(Token, Token));
        Assert.False(GeminiProxy.IsAuthorized(Token[..^1], Token));
        Assert.False(GeminiProxy.IsAuthorized(Token, string.Empty));
    }

    private async Task<(int Status, string Body)> SendAsync(string? token, string requestBody, string target = Target)
    {
        var services = new ServiceCollection().AddLogging().BuildServiceProvider();
        var context = new DefaultHttpContext { RequestServices = services };
        context.Request.Method = "POST";
        context.Request.Body = new MemoryStream(Encoding.UTF8.GetBytes(requestBody));
        if (token is not null)
        {
            context.Request.Headers[GeminiProxy.KeyHeader] = token;
        }

        var response = new MemoryStream();
        context.Response.Body = response;

        var result = await GeminiProxy.ForwardAsync(context, target, _gemini, Options.Create(_options), NullLoggerFactory.Instance);
        await result.ExecuteAsync(context);

        return (context.Response.StatusCode, Encoding.UTF8.GetString(response.ToArray()));
    }

    /// <summary>Gemini de mentira: guarda lo que le llega y responde lo que se le diga.</summary>
    private sealed class FakeGemini : HttpMessageHandler, IHttpClientFactory
    {
        private HttpStatusCode _status = HttpStatusCode.OK;
        private string _body = "{}";
        private bool _fail;

        public List<(Uri Uri, string? Key, string Body)> Requests { get; } = [];

        public void Respond(HttpStatusCode status, string body)
        {
            _status = status;
            _body = body;
        }

        public void Fail() => _fail = true;

        public HttpClient CreateClient(string name) => new(this, disposeHandler: false);

        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            if (_fail)
            {
                throw new HttpRequestException("Sin conexión");
            }

            var key = request.Headers.TryGetValues(GeminiProxy.KeyHeader, out var values) ? values.Single() : null;
            var body = request.Content is null ? string.Empty : await request.Content.ReadAsStringAsync(cancellationToken);
            Requests.Add((request.RequestUri!, key, body));
            return new HttpResponseMessage(_status) { Content = new StringContent(_body, Encoding.UTF8, "application/json") };
        }
    }
}
