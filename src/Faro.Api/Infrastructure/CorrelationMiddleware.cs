namespace Faro.Api.Infrastructure;

/// <summary>
/// Gives every request a correlation id (the caller's X-Correlation-Id if it is safe, else a new one),
/// echoes it in the response and opens a logging scope with CorrelationId and TenantId, so every log line
/// of the request carries both.
/// Le da a cada request un id de correlación (el X-Correlation-Id de quien llama si es seguro, si no uno nuevo),
/// lo devuelve en la respuesta y abre un scope de logging con CorrelationId y TenantId, así que cada línea
/// de log de la request lleva ambos.
/// </summary>
internal sealed class CorrelationMiddleware(RequestDelegate next, ILogger<CorrelationMiddleware> logger)
{
    public const string HeaderName = "X-Correlation-Id";
    public const string ItemKey = "Faro.CorrelationId";
    private const int MaxLength = 64;

    public async Task InvokeAsync(HttpContext context)
    {
        ArgumentNullException.ThrowIfNull(context);

        var correlationId = Accept(context.Request.Headers[HeaderName].FirstOrDefault()) ?? System.Diagnostics.Activity.Current?.TraceId.ToString() ?? Guid.NewGuid().ToString("N");
        context.Items[ItemKey] = correlationId;
        System.Diagnostics.Activity.Current?.SetTag("faro.correlation_id", correlationId);
        // OnStarting, because the exception handler clears headers set earlier. / OnStarting, porque el manejador de excepciones borra las cabeceras puestas antes.
        context.Response.OnStarting(() =>
        {
            context.Response.Headers[HeaderName] = correlationId;
            return Task.CompletedTask;
        });

        var scope = new Dictionary<string, object?> { ["CorrelationId"] = correlationId };
        if (context.GetRouteValue("tenantId") is string tenantId)
        {
            scope["TenantId"] = tenantId;
            System.Diagnostics.Activity.Current?.SetTag("faro.tenant_id", tenantId);
        }

        using (logger.BeginScope(scope))
        {
            await next(context).ConfigureAwait(false);
        }
    }

    // Only letters, digits, '-', '_' and '.' up to 64 chars: the value ends up in logs and headers, so no free text.
    // Solo letras, dígitos, '-', '_' y '.' hasta 64: el valor termina en logs y cabeceras, así que nada de texto libre.
    private static string? Accept(string? value) =>
        !string.IsNullOrEmpty(value) && value.Length <= MaxLength && value.All(c => char.IsAsciiLetterOrDigit(c) || c is '-' or '_' or '.')
            ? value
            : null;
}
