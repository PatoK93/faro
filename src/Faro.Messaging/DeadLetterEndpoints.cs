using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;

namespace Faro.Messaging;

public static class DeadLetterEndpoints
{
    /// <summary>
    /// Admin endpoints to inspect and replay dead-lettered messages of the queues this service owns. Mapped only when Messaging:AdminEndpoints is true.
    /// Endpoints de administración para ver y reprocesar los mensajes muertos de las colas de este servicio. Se mapean solo si Messaging:AdminEndpoints es true.
    /// </summary>
    public static IEndpointRouteBuilder MapDeadLetterAdmin(this IEndpointRouteBuilder routes, params string[] queues)
    {
        ArgumentNullException.ThrowIfNull(routes);
        var group = routes.MapGroup("/admin/dead-letters").ExcludeFromDescription();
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
