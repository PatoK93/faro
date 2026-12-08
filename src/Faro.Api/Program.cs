using System.Text.Json.Serialization;
using System.Threading.RateLimiting;
using Asp.Versioning;
using Faro.Api.Endpoints;
using Faro.Api.Infrastructure;
using Faro.Api.Services;
using Faro.Domain;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Options;

var builder = WebApplication.CreateBuilder(args);

// Structured logging: one JSON object per line, ready for a log collector (step 14).
// Logging estructurado: un objeto JSON por línea, listo para un recolector de logs (paso 14).
builder.Logging.ClearProviders();
builder.Logging.AddJsonConsole(o => o.IncludeScopes = true);

// Options pattern, validated at startup. / Patrón de opciones, validado al arrancar.
builder.Services.AddOptions<RateLimitOptions>().BindConfiguration(RateLimitOptions.Section).ValidateDataAnnotations().ValidateOnStart();
builder.Services.AddOptions<ExpirationOptions>().BindConfiguration(ExpirationOptions.Section).ValidateDataAnnotations().ValidateOnStart();

builder.Services.ConfigureHttpJsonOptions(o => o.SerializerOptions.Converters.Add(new JsonStringEnumConverter()));

// Lifetimes: singleton = state and pure services; scoped = per request; the clock is injectable (TimeProvider).
// Ciclos de vida: singleton = estado y servicios puros; scoped = por request; el reloj se inyecta (TimeProvider).
builder.Services.TryAddSingleton(TimeProvider.System);
builder.Services.AddSingleton<FaroStore>();
builder.Services.AddSingleton(sp => new BookingScheduler(sp.GetRequiredService<TimeProvider>()));
builder.Services.AddScoped<FaroService>();
builder.Services.AddHostedService<PendingBookingSweeper>();

builder.Services.AddValidation();
builder.Services.AddProblemDetails(o => o.CustomizeProblemDetails = c =>
    {
        c.ProblemDetails.Extensions["traceId"] = c.HttpContext.TraceIdentifier;
        if (c.HttpContext.Items[CorrelationMiddleware.ItemKey] is string correlationId)
        {
            c.ProblemDetails.Extensions["correlationId"] = correlationId;
        }
    });
builder.Services.AddExceptionHandler<ProblemExceptionHandler>();

builder.Services.AddApiVersioning(o =>
{
    o.DefaultApiVersion = new ApiVersion(1, 0);
    o.AssumeDefaultVersionWhenUnspecified = false;
    o.ReportApiVersions = true;
});
builder.Services.AddOpenApi("v1");

builder.Services.AddRateLimiter(o =>
{
    o.RejectionStatusCode = StatusCodes.Status429TooManyRequests;
    o.AddPolicy("per-client", http =>
    {
        var limits = http.RequestServices.GetRequiredService<IOptions<RateLimitOptions>>().Value;
        return RateLimitPartition.GetFixedWindowLimiter(
            http.Connection.RemoteIpAddress?.ToString() ?? "unknown",
            _ => new FixedWindowRateLimiterOptions { PermitLimit = limits.PermitLimit, Window = TimeSpan.FromSeconds(limits.WindowSeconds) });
    });
    o.OnRejected = async (ctx, ct) =>
    {
        if (ctx.Lease.TryGetMetadata(MetadataName.RetryAfter, out var retry))
        {
            ctx.HttpContext.Response.Headers.RetryAfter = ((int)retry.TotalSeconds).ToString(System.Globalization.CultureInfo.InvariantCulture);
        }

        ctx.HttpContext.Response.StatusCode = StatusCodes.Status429TooManyRequests;
        await ctx.HttpContext.Response.WriteAsJsonAsync(
            new ProblemDetails { Status = 429, Title = "Too many requests", Type = "urn:faro:problem:rate-limited" }, ct).ConfigureAwait(false);
    };
});

var app = builder.Build();

// Pipeline order matters: errors first, then limits, then endpoints.
// El orden del pipeline importa: primero errores, después límites, después endpoints.
app.UseMiddleware<CorrelationMiddleware>();
app.UseExceptionHandler();
app.UseStatusCodePages();
app.UseRateLimiter();

app.MapOpenApi();
app.MapFaro();

app.Run();

/// <summary>Entry point marker so tests can start the app in memory. / Marca del punto de entrada para arrancar la app en memoria en los tests.</summary>
internal partial class Program
{
}
