using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;

namespace Faro.Messaging;

public static class DeadLetterEndpoints
{
    /// <summary>
    /// Admin endpoints to inspect and replay dead-lettered messages of the queues this service owns. Mapped only when Messaging:AdminEndpoints is true, and always protected by what the host passes in <paramref name="protect"/>.
    /// Endpoints de administración para ver y reprocesar los mensajes muertos de las colas de este servicio. Se mapean solo si Messaging:AdminEndpoints es true y siempre protegidos por lo que el host pase en <paramref name="protect"/>.
    /// </summary>
    public static IEndpointRouteBuilder MapDeadLetterAdmin(this IEndpointRouteBuilder routes, Action<RouteGroupBuilder> protect, params string[] queues)
    {
        ArgumentNullException.ThrowIfNull(routes);
        ArgumentNullException.ThrowIfNull(protect);
        var group = routes.MapGroup("/admin/dead-letters").ExcludeFromDescription();
        protect(group); // who may call these endpoints is decided by the host (user policy or service key) / quién puede llamar lo decide el host (policy de usuario o clave de servicio)
        group.AddEndpointFilter(async (ctx, next) =>
        {
            var options = ctx.HttpContext.RequestServices.GetRequiredService<IOptions<MessagingOptions>>().Value;
            return options.AdminEndpoints ? await next(ctx).ConfigureAwait(false) : Results.NotFound();
        });
        group.MapGet("/{queue}", async (string queue, IMessageTransport transport, CancellationToken ct) =>
            queues.Contains(queue, StringComparer.Ordinal)
                ? Results.Ok(await transport.PeekDeadLettersAsync(queue, 50, ct).ConfigureAwait(false))
                : Results.NotFound());
        group.MapPost("/{queue}/replay", async (string queue, IMessageTransport transport, CancellationToken ct) =>
            queues.Contains(queue, StringComparer.Ordinal)
                ? Results.Ok(new { replayed = await transport.ReplayDeadLettersAsync(queue, 50, ct).ConfigureAwait(false) })
                : Results.NotFound());
        return routes;
    }
}
