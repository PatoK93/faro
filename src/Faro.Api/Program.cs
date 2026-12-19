using System.Reflection;
using System.Text.Json.Serialization;
using System.Threading.RateLimiting;
using Asp.Versioning;
using Faro.Ai;
using Faro.Api.Data;
using Faro.Api.Endpoints;
using Faro.Api.Infrastructure;
using Faro.Api.Security;
using Faro.Api.Services;
using Faro.Azure;
using Faro.Billing.Contracts;
using Faro.Messaging;
using Faro.Observability;
using Faro.Notifications.Application;
using MediatR;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.OutputCaching;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Options;
using Microsoft.FeatureManagement;
using Scalar.AspNetCore;
using Microsoft.AspNetCore.HttpOverrides;
using StackExchange.Redis;

var builder = WebApplication.CreateBuilder(args);

// Optional Azure sources (UC-91, UC-92): Key Vault and App Configuration with the managed identity, only when their addresses are configured; otherwise nothing changes.
// Fuentes opcionales de Azure (UC-91, UC-92): Key Vault y App Configuration con la identidad administrada, solo si sus direcciones están configuradas; si no, nada cambia.
builder.AddFaroAzure();
builder.Services.AddFeatureManagement();
// MCP server over HTTP, stateless (every call carries its own token) (UC-136). / Servidor MCP por HTTP, sin estado (cada llamada trae su token).
builder.Services.AddMcpServer().WithHttpTransport(o => o.Stateless = true).WithTools<Faro.Api.Mcp.FaroMcpTools>();

// Structured logging: one JSON object per line, ready for a log collector (step 14).
// Logging estructurado: un objeto JSON por línea, listo para un recolector de logs (paso 14).
builder.Logging.ClearProviders();
builder.Logging.AddJsonConsole(o => o.IncludeScopes = true);
// OpenTelemetry (step 14): logs, metrics and traces by OTLP; off or silent when no collector is configured. / OpenTelemetry (paso 14): logs, métricas y trazas por OTLP; apagado o silencioso sin collector.
builder.AddFaroTelemetry("faro-api");

// Options pattern, validated at startup. / Patrón de opciones, validado al arrancar.
builder.Services.AddOptions<RateLimitOptions>().BindConfiguration(RateLimitOptions.Section).ValidateDataAnnotations().ValidateOnStart();

builder.Services.AddOptions<CorsOptions>().BindConfiguration(CorsOptions.Section);
builder.Services.AddOptions<SeedOptions>().BindConfiguration(SeedOptions.Section);
builder.Services.AddOptions<RedisOptions>().BindConfiguration(RedisOptions.Section);
builder.Services.AddOptions<DatabaseOptions>().BindConfiguration(DatabaseOptions.Section);

// SQL Server through EF Core: one DbContext per request (scoped) is the unit of work. The connection string comes from
// configuration (user-secrets or environment), never from code.
// SQL Server con EF Core: un DbContext por request (scoped) es la unidad de trabajo. La cadena de conexión sale de la
// configuración (user-secrets o entorno), nunca del código.
builder.Services.AddDbContext<FaroDbContext>((sp, o) => o.UseSqlServer(
    builder.Configuration.GetConnectionString("Faro") ?? throw new InvalidOperationException("Set ConnectionStrings:Faro (dotnet user-secrets)."),
    sql => sql.MigrationsAssembly(typeof(FaroDbContext).Assembly.FullName))
    .AddInterceptors(
        new TenantSessionInterceptor(),
        new SlowCommandInterceptor(sp.GetRequiredService<ILogger<SlowCommandInterceptor>>(), TimeSpan.FromMilliseconds(sp.GetRequiredService<IOptions<DatabaseOptions>>().Value.SlowCommandMs))));

// Redis is optional (Redis:Enabled): the choice is made when the cache is first resolved, so test and environment
// overrides apply. Without it the availability cache is simply off.
// Redis es opcional (Redis:Enabled): la elección se hace al resolver la caché por primera vez, así que valen los
// overrides de tests y de entorno. Sin Redis la caché de disponibilidad queda apagada.
builder.Services.AddSingleton<RedisConnection>();
builder.Services.AddSingleton<IAvailabilityCache>(sp =>
{
    IAvailabilityCache inner;
    if (sp.GetRequiredService<RedisConnection>().Multiplexer is not { } mux)
    {
        inner = new NoAvailabilityCache();
    }
    else
    {
        inner = new RedisAvailabilityCache(mux, sp.GetRequiredService<ILogger<RedisAvailabilityCache>>(), RedisAvailabilityCache.CreatePipeline(sp.GetRequiredService<TimeProvider>()));
    }

    // The "availability-cache" feature flag turns the cache on and off without a redeploy (UC-93). / El feature flag "availability-cache" enciende y apaga la caché sin redesplegar (UC-93).
    return new FlaggedAvailabilityCache(inner, sp.GetRequiredService<IFeatureManager>());
});

// Output caching of the tenant catalog reads (UC-220): Redis store when Redis is on (shared by every pod, fails open), the in-memory store otherwise.
// Output caching de las lecturas del catálogo del tenant (UC-220): store Redis si Redis está prendido (compartido por todos los pods, falla abierto), en memoria si no.
builder.Services.AddOutputCache(o => o.AddPolicy(TenantCatalogPolicy.Name, new TenantCatalogPolicy()));
builder.Services.AddSingleton<IOutputCacheStore>(sp => sp.GetRequiredService<RedisConnection>().Multiplexer is { } mux
    ? new RedisOutputCacheStore(mux, sp.GetRequiredService<ILogger<RedisOutputCacheStore>>(), RedisAvailabilityCache.CreatePipeline(sp.GetRequiredService<TimeProvider>()))
    : new InMemoryOutputCacheStore(sp.GetRequiredService<TimeProvider>()));

// CORS: the browser blocks cross-origin calls unless the API says the origin is allowed (Postman has no such check).
// CORS: el navegador bloquea llamadas entre orígenes salvo que la API autorice el origen (Postman no tiene ese chequeo).
var allowedOrigins = builder.Configuration.GetSection(CorsOptions.Section).Get<CorsOptions>()?.AllowedOrigins ?? [];
builder.Services.AddCors(o => o.AddDefaultPolicy(p => p
    .WithOrigins(allowedOrigins)
    .AllowAnyMethod()
    .WithHeaders("Content-Type", "Idempotency-Key", "Authorization", "X-Correlation-Id", "traceparent", "tracestate")
    .WithExposedHeaders("Idempotency-Replayed", "Retry-After", "X-Correlation-Id", "Location")));

// Identity (step 10): the API only validates tokens; the login lives in the identity provider (Keycloak locally).
// Identidad (paso 10): la API solo valida tokens; el login vive en el proveedor de identidad (Keycloak en local).
builder.Services.AddFaroAuth();
builder.Services.AddServiceKey(builder.Environment.IsDevelopment());
builder.Services.AddFaroHealth();
// Graceful shutdown (UC-82): after SIGTERM the host stops taking requests and has this long to finish the ones in flight and stop the outbox and consumers.
// Apagado ordenado (UC-82): tras SIGTERM el host deja de aceptar pedidos y tiene este plazo para terminar los que están en curso y detener el outbox y los consumidores.
builder.Services.Configure<HostOptions>(o => o.ShutdownTimeout = TimeSpan.FromSeconds(builder.Configuration.GetValue("Host:ShutdownSeconds", 25)));
// A body larger than this is refused before it is read (API4, resource consumption). / Un cuerpo mayor se rechaza antes de leerlo (API4, consumo de recursos).
builder.WebHost.ConfigureKestrel(k =>
{
    k.Limits.MaxRequestBodySize = 256 * 1024;
    k.AddServerHeader = false; // do not announce the web server (API8) / no anunciar el servidor web (API8)
});

builder.Services.ConfigureHttpJsonOptions(o => o.SerializerOptions.Converters.Add(new JsonStringEnumConverter()));

// Lifetimes: singleton = state and pure services; scoped = per request; the clock is injectable (TimeProvider).
// Ciclos de vida: singleton = estado y servicios puros; scoped = por request; el reloj se inyecta (TimeProvider).
builder.Services.TryAddSingleton(TimeProvider.System);
builder.Services.AddSingleton(sp => new BookingScheduler(sp.GetRequiredService<TimeProvider>()));
// Modular monolith (ADR-003): each module exposes a database port; the one FaroDbContext implements all of them, per request.
// Monolito modular (ADR-003): cada módulo expone un puerto de base de datos; el único FaroDbContext los implementa, por request.
// AI assistant (step 15B): the model, RAG and vector store live in faro-ai (Python, services/ai); the API builds the tenant policies and asks it through a typed client.
// Asistente de IA (paso 15B): el modelo, el RAG y el almacén vectorial viven en faro-ai (Python); la API arma las políticas del tenant y le pregunta por un cliente tipado.
// The attempt timeout is above faro-ai's own limit (60 s) and there are no retries: a question costs model time. / El timeout por intento supera el límite propio de faro-ai y no hay reintentos: una pregunta cuesta tiempo de modelo.
builder.Services.AddFaroAi()
    .AddStandardResilienceHandler(o =>
    {
        o.AttemptTimeout.Timeout = TimeSpan.FromSeconds(80);
        o.TotalRequestTimeout.Timeout = TimeSpan.FromSeconds(90);
        o.Retry.MaxRetryAttempts = 1;
        o.Retry.ShouldHandle = _ => ValueTask.FromResult(false); // never retried / nunca se reintenta
        o.CircuitBreaker.SamplingDuration = TimeSpan.FromSeconds(180);
        o.CircuitBreaker.MinimumThroughput = 4;
        o.CircuitBreaker.BreakDuration = TimeSpan.FromSeconds(15);
    });
builder.Services.AddScoped<IPolicySource, TenantPolicySource>();
builder.Services.AddScoped<ITenantsDb>(sp => sp.GetRequiredService<FaroDbContext>());
builder.Services.AddScoped<IBookingsDb>(sp => sp.GetRequiredService<FaroDbContext>());
builder.Services.AddScoped<IMessagingDb>(sp => sp.GetRequiredService<FaroDbContext>());
builder.Services.AddScoped<INotificationsDb>(sp => sp.GetRequiredService<FaroDbContext>());

// MediatR (ADR-004): one request, one handler; handlers and event listeners are found in each module's assembly.
// MediatR (ADR-004): una solicitud, un manejador; manejadores y oyentes de eventos se buscan en el ensamblado de cada módulo.
builder.Services.AddMediatR(c =>
{
    c.LicenseKey = builder.Configuration["MediatR:LicenseKey"];
    c.RegisterServicesFromAssemblies(
        typeof(ITenantsDb).Assembly, typeof(IBookingsDb).Assembly, typeof(INotificationsDb).Assembly);
});
// Background jobs (ADR-024): Hangfire replaced the PendingBookingSweeper hosted service. / Trabajos en segundo plano (ADR-024): Hangfire reemplazó al servicio PendingBookingSweeper.
builder.Services.AddFaroJobs();

// Messaging (ADR-007, ADR-008): this process orchestrates the payment saga. It sends commands to Billing through the outbox and applies Billing's replies
// through the idempotent receiver. Billing is another process with its own database.
// Mensajería (ADR-007, ADR-008): este proceso orquesta la saga de pago. Envía comandos a Facturación por el outbox y aplica sus respuestas por el receptor
// idempotente. Facturación es otro proceso con su propia base.
builder.Services.AddMessaging(builder.Configuration);
builder.Services.AddMessageHandler<BookingPaymentApproved, PaymentApprovedHandler>(isolation: System.Data.IsolationLevel.Serializable);
builder.Services.AddMessageHandler<BookingPaymentRejected, PaymentRejectedHandler>();
builder.Services.AddMessageHandler<BookingPaymentTimedOut, PaymentTimedOutHandler>();
builder.Services.AddMessageHandler<InvoiceVoided, InvoiceVoidedHandler>();
builder.Services.AddQueueConsumer(Queues.BookingReplies, "bookings");
builder.Services.AddOutboxPublisher();

// Synchronous reads from Billing over HTTP, with the standard resilience pipeline: timeout per try, retries with backoff and jitter, circuit breaker.
// Lecturas sincrónicas a Facturación por HTTP, con el pipeline estándar de resiliencia: timeout por intento, reintentos con backoff y jitter, circuit breaker.
builder.Services.AddOptions<BillingServiceOptions>().BindConfiguration(BillingServiceOptions.Section);
builder.Services.AddHttpClient<BillingClient>((sp, http) =>
    http.BaseAddress = new Uri(sp.GetRequiredService<IOptions<BillingServiceOptions>>().Value.BaseUrl))
    .AddServiceKeyHeader()
    .AddStandardResilienceHandler(o =>
    {
        o.AttemptTimeout.Timeout = TimeSpan.FromSeconds(2);
        o.TotalRequestTimeout.Timeout = TimeSpan.FromSeconds(8);
        o.Retry.MaxRetryAttempts = 2;
        o.Retry.Delay = TimeSpan.FromMilliseconds(200);
        o.CircuitBreaker.SamplingDuration = TimeSpan.FromSeconds(10);
        o.CircuitBreaker.MinimumThroughput = 4;
        o.CircuitBreaker.BreakDuration = TimeSpan.FromSeconds(15);
    });

builder.Services.AddValidation();
builder.Services.AddProblemDetails(o => o.CustomizeProblemDetails = c =>
    {
        c.ProblemDetails.Extensions["traceId"] = System.Diagnostics.Activity.Current?.TraceId.ToString() ?? c.HttpContext.TraceIdentifier; // the W3C trace id: paste it in Grafana/Tempo / el trace id W3C: pegarlo en Grafana/Tempo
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
        // Signed-in callers are counted by token subject, so a shared office IP does not share one budget and a stolen IP does not borrow another's (UC-75).
        // Anonymous callers (no valid token, e.g. someone guessing) are counted by IP with a lower limit.
        // A los autenticados se los cuenta por sujeto del token, así una IP compartida no comparte presupuesto (UC-75). A los anónimos (sin token válido) por IP y con un límite menor.
        var limits = http.RequestServices.GetRequiredService<IOptions<RateLimitOptions>>().Value;
        var subject = http.User.FindFirst("sub")?.Value;
        return subject is not null
            ? RateLimitPartition.GetFixedWindowLimiter("sub:" + subject, _ => new FixedWindowRateLimiterOptions { PermitLimit = limits.PermitLimit, Window = TimeSpan.FromSeconds(limits.WindowSeconds) })
            : RateLimitPartition.GetFixedWindowLimiter("ip:" + (http.Connection.RemoteIpAddress?.ToString() ?? "unknown"), _ => new FixedWindowRateLimiterOptions { PermitLimit = limits.AnonymousPermitLimit, Window = TimeSpan.FromSeconds(limits.WindowSeconds) });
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
// Behind Faro.Gateway (ADR-023) the caller IP arrives in X-Forwarded-For; trusting it is opt-in (Gateway:TrustForwardedHeaders), only where the gateway is the one door. Without it the per-IP limit would count the gateway.
// Detrás de Faro.Gateway (ADR-023) la IP del cliente llega en X-Forwarded-For; confiar en ella es opcional (Gateway:TrustForwardedHeaders), solo donde el gateway es la única puerta. Sin eso el límite por IP contaría al gateway.
if (app.Configuration.GetValue("Gateway:TrustForwardedHeaders", false))
{
    var forwarded = new ForwardedHeadersOptions { ForwardedHeaders = ForwardedHeaders.XForwardedFor | ForwardedHeaders.XForwardedProto | ForwardedHeaders.XForwardedHost };
    forwarded.KnownIPNetworks.Clear();
    forwarded.KnownProxies.Clear();
    app.UseForwardedHeaders(forwarded);
}

app.UseFaroAzure(); // refreshes App Configuration (feature flags) per request; no-op without it / refresca App Configuration (feature flags) por request; sin efecto si no está
app.UseMiddleware<CorrelationMiddleware>();
app.UseExceptionHandler();
app.UseStatusCodePages();
app.UseMiddleware<SecurityHeadersMiddleware>();
if (!app.Environment.IsDevelopment())
{
    app.UseHsts();
}

app.UseCors();
// Order: who you are, then how many requests you may make, then what you may do. / Orden: quién sos, cuántos pedidos podés hacer, qué podés hacer.
app.UseAuthentication();
app.UseRateLimiter();
app.UseAuthorization();
app.UseOutputCache(); // after authorization: a caller who may not read the tenant never reaches the cache / después de autorizar: quien no puede leer el tenant nunca llega a la caché

app.MapFaroHealth();
// Deployed version for the post-deploy smoke test and rollbacks (UC-104). Operational, not part of the OpenAPI contract. / Versión desplegada para la prueba de humo y los rollbacks (UC-104). Operativo, fuera del contrato OpenAPI.
app.MapGet("/version", () => Results.Ok(new { version = typeof(Program).Assembly.GetCustomAttribute<AssemblyInformationalVersionAttribute>()?.InformationalVersion ?? "unknown" })).ExcludeFromDescription().AllowAnonymous();
app.MapOpenApi().AllowAnonymous();
if (!app.Environment.IsDevelopment())
{
    // Without Development there is no UI: say where the contract is. / Sin Development no hay UI: indicar dónde está el contrato.
    app.MapGet("/", () => Results.Ok(new { name = "Faro API", environment = app.Environment.EnvironmentName, openapi = "/openapi/v1.json", ui = "Set ASPNETCORE_ENVIRONMENT=Development for /scalar" })).ExcludeFromDescription().AllowAnonymous();
}
if (app.Environment.IsDevelopment())
{
    // .NET 10 ships the OpenAPI document but no browser UI (Swagger UI left the template): Scalar reads /openapi/v1.json.
    // .NET 10 trae el documento OpenAPI pero no una UI (Swagger UI salió de la plantilla): Scalar lee /openapi/v1.json.
    // "/" has no endpoint: send the browser to the API UI. / "/" no tiene endpoint: llevar al navegador a la UI.
    app.MapGet("/", () => Results.Redirect("/scalar")).ExcludeFromDescription().AllowAnonymous();
    app.MapScalarApiReference(o => o.WithTitle("Faro API v1").AddDocument("v1", routePattern: "/openapi/{documentName}.json")).AllowAnonymous();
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
        var seed = startup.ServiceProvider.GetRequiredService<IOptions<SeedOptions>>().Value;
        await BulkSeeder.SeedAsync(db, startup.ServiceProvider.GetRequiredService<TimeProvider>(), seed.BulkMembers, seed.BulkBookings, CancellationToken.None).ConfigureAwait(false);
    }
}

app.UseFaroJobs();
app.MapFaro();
app.MapAssistant();
app.MapMcp("/mcp").RequireAuthorization(p => p.RequireAuthenticatedUser()).RequireRateLimiting("per-client"); // MCP server (UC-136): tenant and member come from the token / servidor MCP: tenant y miembro salen del token
app.MapDeadLetterAdmin(g => g.RequireAuthorization(FaroPolicies.Platform), Queues.BookingReplies);

await app.RunAsync().ConfigureAwait(false);

/// <summary>Entry point marker so tests can start the app in memory. / Marca del punto de entrada para arrancar la app en memoria en los tests.</summary>
internal partial class Program
{
}
