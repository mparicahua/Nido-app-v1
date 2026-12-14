using System.Net;
using Nido.Core.Abstractions;

namespace Nido.Tests.Support;

/// <summary>Intérprete falso: devuelve un resultado preparado y recuerda lo que recibió.</summary>
internal sealed class FakeInterpreter : IUtteranceInterpreter
{
    public InterpretationResult Next { get; set; } = InterpretationResult.NotConfigured;

    public List<(string Utterance, InterpretationContext Context)> Received { get; } = [];

    public Task<InterpretationResult> InterpretAsync(string utterance, InterpretationContext context, CancellationToken cancellationToken = default)
    {
        Received.Add((utterance, context));
        return Task.FromResult(Next);
    }
}

/// <summary>Almacén de clave en memoria: <see cref="Key"/> es la del usuario y gana a <see cref="BuildDefault"/>.</summary>
internal sealed class InMemoryApiKeyStore : IApiKeyStore
{
    public string? Key { get; set; }

    public string? BuildDefault { get; set; }

    public Task<ApiKey?> GetAsync(CancellationToken cancellationToken = default) =>
        Task.FromResult(
            Key is not null ? new ApiKey(Key, ApiKeySource.User)
            : BuildDefault is not null ? new ApiKey(BuildDefault, ApiKeySource.BuildDefault)
            : null);

    public Task SaveAsync(string apiKey, CancellationToken cancellationToken = default)
    {
        Key = apiKey;
        return Task.CompletedTask;
    }

    public Task ClearAsync(CancellationToken cancellationToken = default)
    {
        Key = null;
        return Task.CompletedTask;
    }
}

/// <summary>Servidor HTTP falso: responde lo preparado y guarda la petición para inspeccionarla.</summary>
internal sealed class StubHttpHandler(Func<HttpRequestMessage, CancellationToken, Task<HttpResponseMessage>> respond) : HttpMessageHandler
{
    public HttpRequestMessage? LastRequest { get; private set; }

    public string? LastBody { get; private set; }

    public int Calls { get; private set; }

    public static StubHttpHandler Returning(HttpStatusCode status, string body) =>
        new((_, _) => Task.FromResult(new HttpResponseMessage(status) { Content = new StringContent(body) }));

    protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
    {
        Calls++;
        LastRequest = request;
        LastBody = request.Content is null ? null : await request.Content.ReadAsStringAsync(cancellationToken);
        return await respond(request, cancellationToken);
    }
}

/// <summary>Lector de fotos falso: devuelve un resultado preparado y recuerda la foto que recibió.</summary>
internal sealed class FakeNoteReader : INoteReader
{
    public NoteReadResult Next { get; set; } = NoteReadResult.NotConfigured;

    public List<NoteImage> Received { get; } = [];

    public Task<NoteReadResult> ReadAsync(NoteImage image, InterpretationContext context, CancellationToken cancellationToken = default)
    {
        Received.Add(image);
        return Task.FromResult(Next);
    }
}
