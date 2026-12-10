using System.Text.Json.Serialization;
using System.Threading.RateLimiting;
using Asp.Versioning;
using Faro.Api.Data;
using Faro.Api.Endpoints;
using Faro.Api.Infrastructure;
using Faro.Api.Services;
using Faro.Billing.Application;
using Faro.Notifications.Application;
using MediatR;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Options;
using Scalar.AspNetCore;
using StackExchange.Redis;

var builder = WebApplication.CreateBuilder(args);

// Structured logging: one JSON object per line, ready for a log collector (step 14).
// Logging estructurado: un objeto JSON por línea, listo para un recolector de logs (paso 14).
builder.Logging.ClearProviders();
builder.Logging.AddJsonConsole(o => o.IncludeScopes = true);

// Options pattern, validated at startup. / Patrón de opciones, validado al arrancar.
builder.Services.AddOptions<RateLimitOptions>().BindConfiguration(RateLimitOptions.Section).ValidateDataAnnotations().ValidateOnStart();
builder.Services.AddOptions<ExpirationOptions>().BindConfiguration(ExpirationOptions.Section).ValidateDataAnnotations().ValidateOnStart();

builder.Services.AddOptions<CorsOptions>().BindConfiguration(CorsOptions.Section);
builder.Services.AddOptions<SeedOptions>().BindConfiguration(SeedOptions.Section);
builder.Services.AddOptions<RedisOptions>().BindConfiguration(RedisOptions.Section);
builder.Services.AddOptions<DatabaseOptions>().BindConfiguration(DatabaseOptions.Section);

// SQL Server through EF Core: one DbContext per request (scoped) is the unit of work. The connection string comes from
// configuration (user-secrets or environment), never from code.
// SQL Server con EF Core: un DbContext por request (scoped) es la unidad de trabajo. La cadena de conexión sale de la
// configuración (user-secrets o entorno), nunca del código.
builder.Services.AddDbContext<FaroDbContext>(o => o.UseSqlServer(
    builder.Configuration.GetConnectionString("Faro") ?? throw new InvalidOperationException("Set ConnectionStrings:Faro (dotnet user-secrets)."),
    sql => sql.MigrationsAssembly(typeof(FaroDbContext).Assembly.FullName)));

// Redis is optional (Redis:Enabled): the choice is made when the cache is first resolved, so test and environment
// overrides apply. Without it the availability cache is simply off.
// Redis es opcional (Redis:Enabled): la elección se hace al resolver la caché por primera vez, así que valen los
// overrides de tests y de entorno. Sin Redis la caché de disponibilidad queda apagada.
builder.Services.AddSingleton<IAvailabilityCache>(sp =>
{
    var redis = sp.GetRequiredService<IOptions<RedisOptions>>().Value;
    if (!redis.Enabled || string.IsNullOrWhiteSpace(redis.ConnectionString))
    {
        return new NoAvailabilityCache();
    }

    var options = ConfigurationOptions.Parse(redis.ConnectionString);
    options.AbortOnConnectFail = false; // start even if Redis is down; the cache fails open
    options.SyncTimeout = 700;
    options.AsyncTimeout = 700;
    return new RedisAvailabilityCache(ConnectionMultiplexer.Connect(options), sp.GetRequiredService<ILogger<RedisAvailabilityCache>>());
});

// CORS: the browser blocks cross-origin calls unless the API says the origin is allowed (Postman has no such check).
// CORS: el navegador bloquea llamadas entre orígenes salvo que la API autorice el origen (Postman no tiene ese chequeo).
var allowedOrigins = builder.Configuration.GetSection(CorsOptions.Section).Get<CorsOptions>()?.AllowedOrigins ?? [];
builder.Services.AddCors(o => o.AddDefaultPolicy(p => p
    .WithOrigins(allowedOrigins)
    .AllowAnyMethod()
    .WithHeaders("Content-Type", "Idempotency-Key", "Authorization", "X-Correlation-Id")
    .WithExposedHeaders("Idempotency-Replayed", "Retry-After", "X-Correlation-Id", "Location")));

builder.Services.ConfigureHttpJsonOptions(o => o.SerializerOptions.Converters.Add(new JsonStringEnumConverter()));

// Lifetimes: singleton = state and pure services; scoped = per request; the clock is injectable (TimeProvider).
// Ciclos de vida: singleton = estado y servicios puros; scoped = por request; el reloj se inyecta (TimeProvider).
builder.Services.TryAddSingleton(TimeProvider.System);
builder.Services.AddSingleton(sp => new BookingScheduler(sp.GetRequiredService<TimeProvider>()));
// Modular monolith (ADR-003): each module exposes a database port; the one FaroDbContext implements all of them, per request.
// Monolito modular (ADR-003): cada módulo expone un puerto de base de datos; el único FaroDbContext los implementa, por request.
builder.Services.AddScoped<ITenantsDb>(sp => sp.GetRequiredService<FaroDbContext>());
builder.Services.AddScoped<IBookingsDb>(sp => sp.GetRequiredService<FaroDbContext>());
builder.Services.AddScoped<IBillingDb>(sp => sp.GetRequiredService<FaroDbContext>());
builder.Services.AddScoped<INotificationsDb>(sp => sp.GetRequiredService<FaroDbContext>());

// MediatR (ADR-004): one request, one handler; handlers and event listeners are found in each module's assembly.
// MediatR (ADR-004): una solicitud, un manejador; manejadores y oyentes de eventos se buscan en el ensamblado de cada módulo.
builder.Services.AddMediatR(c =>
{
    c.LicenseKey = builder.Configuration["MediatR:LicenseKey"];
    c.RegisterServicesFromAssemblies(
        typeof(ITenantsDb).Assembly, typeof(IBookingsDb).Assembly, typeof(IBillingDb).Assembly, typeof(INotificationsDb).Assembly);
});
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
builder.Services.AddOpenApi("v1", o => o.AddFaroTransformers());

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
app.UseCors();
app.UseRateLimiter();

app.MapOpenApi();
if (!app.Environment.IsDevelopment())
{
    // Without Development there is no UI: say where the contract is. / Sin Development no hay UI: indicar dónde está el contrato.
    app.MapGet("/", () => Results.Ok(new { name = "Faro API", environment = app.Environment.EnvironmentName, openapi = "/openapi/v1.json", ui = "Set ASPNETCORE_ENVIRONMENT=Development for /scalar" })).ExcludeFromDescription();
}
if (app.Environment.IsDevelopment())
{
    // .NET 10 ships the OpenAPI document but no browser UI (Swagger UI left the template): Scalar reads /openapi/v1.json.
    // .NET 10 trae el documento OpenAPI pero no una UI (Swagger UI salió de la plantilla): Scalar lee /openapi/v1.json.
    // "/" has no endpoint: send the browser to the API UI. / "/" no tiene endpoint: llevar al navegador a la UI.
    app.MapGet("/", () => Results.Redirect("/scalar")).ExcludeFromDescription();
    app.MapScalarApiReference(o => o.WithTitle("Faro API v1").AddDocument("v1", routePattern: "/openapi/{documentName}.json"));
}

using (var startup = app.Services.CreateScope())
{
    var db = startup.ServiceProvider.GetRequiredService<FaroDbContext>();
    if (startup.ServiceProvider.GetRequiredService<IOptions<DatabaseOptions>>().Value.MigrateOnStartup)
    {
        await db.Database.MigrateAsync().ConfigureAwait(false);
    }

    if (startup.ServiceProvider.GetRequiredService<IOptions<SeedOptions>>().Value.Enabled)
    {
        await DevSeeder.SeedAsync(db, CancellationToken.None).ConfigureAwait(false);
    }
}

app.MapFaro();

await app.RunAsync().ConfigureAwait(false);

/// <summary>Entry point marker so tests can start the app in memory. / Marca del punto de entrada para arrancar la app en memoria en los tests.</summary>
internal partial class Program
{
}
