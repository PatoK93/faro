using Hangfire;
using Faro.Mediation;

namespace Faro.Api.Services;

/// <summary>
/// Hangfire recurring job (step 25, ADR-024): expires Pending bookings nobody confirmed (BR-09) and marks No-show the Confirmed ones nobody checked in (BR-11).
/// It replaces <see cref="PendingBookingSweeper"/>. Idempotent: running it twice finds nothing the second time. <c>DisableConcurrentExecution</c> takes a SQL lock, so two API instances never sweep at once (NFR-107).
/// Trabajo recurrente de Hangfire (paso 25, ADR-024): vence reservas Pendientes que nadie confirmó (BR-09) y marca No-show las Confirmadas sin check-in (BR-11).
/// Reemplaza a <see cref="PendingBookingSweeper"/>. Idempotente: correrlo dos veces no encuentra nada la segunda. <c>DisableConcurrentExecution</c> toma un lock en SQL: dos instancias de la API nunca barren a la vez (NFR-107).
/// </summary>
internal sealed partial class OverdueSweepJob(ISender mediator, ILogger<OverdueSweepJob> logger)
{
    public const string RecurringId = "sweep-overdue-bookings";

    [DisableConcurrentExecution(timeoutInSeconds: 30)]
    [AutomaticRetry(Attempts = 3)]
    public async Task RunAsync(CancellationToken ct)
    {
        var result = await mediator.Send(new SweepOverdueCommand(), ct).ConfigureAwait(false);
        if (result.Expired > 0 || result.NoShows > 0)
        {
            LogSwept(logger, result.Expired, result.NoShows);
        }
    }

    [LoggerMessage(Level = LogLevel.Information, Message = "Expired {Expired} pending bookings and marked {NoShows} no-shows")]
    private static partial void LogSwept(ILogger logger, int expired, int noShows);
}
