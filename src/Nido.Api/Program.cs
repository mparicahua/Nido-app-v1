using System.Threading.RateLimiting;
using Microsoft.Extensions.Options;
using Nido.Api;

var builder = WebApplication.CreateBuilder(args);

builder.Services.AddOptions<NidoApiOptions>().Bind(builder.Configuration.GetSection(NidoApiOptions.Section));
builder.Services.AddHttpClient(GeminiProxy.ClientName, client => client.Timeout = TimeSpan.FromSeconds(45));
builder.Services.AddRateLimiter(limiter =>
{
    limiter.RejectionStatusCode = StatusCodes.Status429TooManyRequests;
    limiter.AddPolicy(GeminiProxy.RateLimitPolicy, context =>
    {
        var perMinute = context.RequestServices.GetRequiredService<IOptions<NidoApiOptions>>().Value.RequestsPerMinute;
        return RateLimitPartition.GetFixedWindowLimiter("nido", _ => new FixedWindowRateLimiterOptions
        {
            PermitLimit = Math.Max(1, perMinute),
            Window = TimeSpan.FromMinutes(1),
            QueueLimit = 0,
        });
    });
});
builder.WebHost.ConfigureKestrel(kestrel => kestrel.Limits.MaxRequestBodySize = GeminiProxy.MaxBodyBytes);

var app = builder.Build();

app.UseRateLimiter();

app.MapGet("/salud", (IOptions<NidoApiOptions> options) =>
    Results.Ok(new { estado = "ok", configurado = options.Value.IsConfigured }));

app.MapPost("/v1beta/models/{target}", GeminiProxy.ForwardAsync)
    .RequireRateLimiting(GeminiProxy.RateLimitPolicy);

await app.RunAsync();
