using Faro.Ai;
using Faro.Api.Security;
using Microsoft.Data.SqlClient;
using Microsoft.EntityFrameworkCore;
using Microsoft.AspNetCore.Diagnostics;
using Microsoft.AspNetCore.Mvc;

namespace Faro.Api.Infrastructure;

/// <summary>
/// Global error handling: turns domain and lookup failures into RFC 9457 Problem Details.
/// Anything else is left to the default handler (500 with no internal detail).
/// Manejo global de errores: convierte fallas de dominio y de búsqueda en Problem Details (RFC 9457).
/// Todo lo demás lo resuelve el manejador por defecto (500 sin detalle interno).
/// </summary>
internal sealed partial class ProblemExceptionHandler(IProblemDetailsService problems, ILogger<ProblemExceptionHandler> logger) : IExceptionHandler
{
    public async ValueTask<bool> TryHandleAsync(HttpContext httpContext, Exception exception, CancellationToken cancellationToken)
    {
        ProblemDetails? problem = exception switch
        {
            DomainException d => FromDomain(d),
            AccessDeniedException a => new ProblemDetails { Status = StatusCodes.Status403Forbidden, Title = "Forbidden", Detail = a.Message, Type = "urn:faro:problem:forbidden" },
            NotFoundException n => new ProblemDetails { Status = StatusCodes.Status404NotFound, Title = "Resource not found", Detail = n.Message, Type = "urn:faro:problem:not-found" },
            ConflictException c => new ProblemDetails { Status = StatusCodes.Status409Conflict, Title = "Conflict", Detail = c.Message, Type = "urn:faro:problem:conflict" },
            RequestValidationException v => new ProblemDetails { Status = StatusCodes.Status400BadRequest, Title = "Bad request", Detail = v.Message, Type = "urn:faro:problem:bad-request" },
            BadHttpRequestException b => new ProblemDetails { Status = StatusCodes.Status400BadRequest, Title = "Bad request", Detail = b.Message, Type = "urn:faro:problem:bad-request" },
            DbUpdateConcurrencyException => new ProblemDetails { Status = StatusCodes.Status409Conflict, Title = "Concurrent change", Detail = "Someone else changed this resource at the same time. Reload it and try again.", Type = "urn:faro:problem:concurrent-change" },
            DbUpdateException { InnerException: SqlException { Number: 2601 or 2627 } } => new ProblemDetails { Status = StatusCodes.Status409Conflict, Title = "Conflict", Detail = "A resource with the same key already exists.", Type = "urn:faro:problem:conflict" },
            IdempotencyKeyReuseException i => new ProblemDetails { Status = StatusCodes.Status422UnprocessableEntity, Title = "Idempotency key reused", Detail = i.Message, Type = "urn:faro:problem:idempotency-key-reuse" },
            BillingUnavailableException b => Unavailable(b),
            InvalidQuestionException q => new ProblemDetails { Status = StatusCodes.Status400BadRequest, Title = "Bad request", Detail = q.Message, Type = "urn:faro:problem:bad-request" },
            AiBudgetExceededException b => new ProblemDetails { Status = StatusCodes.Status429TooManyRequests, Title = "Assistant budget exceeded", Detail = b.Message, Type = "urn:faro:problem:assistant-budget-exceeded" },
            AiUnavailableException a => new ProblemDetails { Status = StatusCodes.Status503ServiceUnavailable, Title = "Assistant unavailable", Detail = a.Message, Type = "urn:faro:problem:assistant-unavailable" },
            _ => null,
        };

        if (problem is null)
        {
            return false;
        }

        var status = problem.Status ?? StatusCodes.Status500InternalServerError;
        var kind = exception.GetType();
        LogHandled(logger, kind, status);

        httpContext.Response.StatusCode = status;
        if (status == StatusCodes.Status503ServiceUnavailable)
        {
            httpContext.Response.Headers.RetryAfter = "10";
        }

        return await problems.TryWriteAsync(new ProblemDetailsContext { HttpContext = httpContext, ProblemDetails = problem, Exception = exception }).ConfigureAwait(false);
    }

    /// <summary>
    /// Status by kind of failure: 404 missing, 403 not allowed, 409 clashes with current state, 422 well formed but breaks a rule.
    /// Estado según el tipo de falla: 404 no existe, 403 no permitido, 409 choca con el estado actual, 422 bien formado pero rompe una regla.
    /// </summary>
    internal static int StatusFor(DomainErrorCode code) => code switch
    {
        DomainErrorCode.SpaceNotFound or DomainErrorCode.LocationNotFound or DomainErrorCode.PlanNotFound => StatusCodes.Status404NotFound,
        DomainErrorCode.CrossTenantOperation or DomainErrorCode.TenantSuspended or DomainErrorCode.MemberBlocked => StatusCodes.Status403Forbidden,
        DomainErrorCode.SpaceNotAvailable
            or DomainErrorCode.MemberHasOverlappingBooking
            or DomainErrorCode.SpaceUnderMaintenance
            or DomainErrorCode.PromoCodeExhausted
            or DomainErrorCode.SpaceInactive
            or DomainErrorCode.LocationInactive
            or DomainErrorCode.BookingExpired
            or DomainErrorCode.InvalidStateTransition
            or DomainErrorCode.CheckInTooEarly
            or DomainErrorCode.CheckInWindowClosed => StatusCodes.Status409Conflict,
        _ => StatusCodes.Status422UnprocessableEntity,
    };

    private static ProblemDetails FromDomain(DomainException d)
    {
        var problem = new ProblemDetails
        {
            Status = StatusFor(d.Code),
            Title = "A business rule was violated",
            Detail = d.Message,
            Type = "urn:faro:problem:" + Kebab(d.Code.ToString()),
        };
        problem.Extensions["code"] = d.Code.ToString();
        problem.Extensions["rule"] = d.Rule;
        return problem;
    }

    private static ProblemDetails Unavailable(BillingUnavailableException e) =>
        new() { Status = StatusCodes.Status503ServiceUnavailable, Title = "Billing service unavailable", Detail = e.Message, Type = "urn:faro:problem:billing-unavailable" };

    private static string Kebab(string pascal) =>
        string.Concat(pascal.Select((c, i) => i > 0 && char.IsUpper(c) ? "-" + char.ToLowerInvariant(c) : char.ToLowerInvariant(c).ToString()));

    [LoggerMessage(Level = LogLevel.Information, Message = "Handled {ExceptionType} as HTTP {Status}")]
    private static partial void LogHandled(ILogger logger, Type exceptionType, int status);
}
