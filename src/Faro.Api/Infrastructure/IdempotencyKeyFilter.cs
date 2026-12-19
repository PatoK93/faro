using Faro.SharedKernel;

namespace Faro.Api.Infrastructure;

/// <summary>
/// UC-219 (gaps step 5): endpoint filter that validates the optional Idempotency-Key header before the handler runs, following the IETF draft: one value, 1 to 200 visible ASCII
/// characters, otherwise 400. A key reused with another body stays 422 and a retry stays a replay (handler). The draft's 409 for a request still in flight is not used: Faro's
/// handler already resolves the race by replaying the first result, a stronger answer for the client.
/// UC-219 (gaps, paso 5): filtro de endpoint que valida el header opcional Idempotency-Key antes del manejador, según el draft del IETF: un solo valor, de 1 a 200 caracteres
/// ASCII visibles, si no 400. Una clave reusada con otro cuerpo sigue en 422 y un reintento sigue siendo replay (manejador). El 409 del draft para una request en vuelo no se usa:
/// el manejador de Faro ya resuelve la carrera devolviendo el primer resultado, una respuesta mejor para el cliente.
/// </summary>
internal sealed class IdempotencyKeyFilter : IEndpointFilter
{
    public const string Header = "Idempotency-Key";
    public const int MaxLength = 200;

    public ValueTask<object?> InvokeAsync(EndpointFilterInvocationContext context, EndpointFilterDelegate next)
    {
        ArgumentNullException.ThrowIfNull(context);
        ArgumentNullException.ThrowIfNull(next);
        var values = context.HttpContext.Request.Headers[Header];
        if (values.Count > 1)
        {
            throw new RequestValidationException("Send the Idempotency-Key header only once.");
        }

        if (values.Count == 1 && !IsValid(values[0]))
        {
            throw new RequestValidationException("Idempotency-Key must be 1 to 200 visible ASCII characters.");
        }

        return next(context);
    }

    internal static bool IsValid(string? key) =>
        key is { Length: >= 1 and <= MaxLength } && key.All(c => c is >= '!' and <= '~');
}
