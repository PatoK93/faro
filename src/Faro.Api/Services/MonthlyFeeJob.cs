using Hangfire;
using Faro.Mediation;

namespace Faro.Api.Services;

/// <summary>
/// Hangfire recurring job (UC-214, BR-58): on the first day of each month, 00:00 UTC, asks Billing for the monthly fee of every plan member. Idempotent (one invoice per
/// member and month), so a rerun, a second API instance or a missed day recovered later never charges twice. <c>DisableConcurrentExecution</c> keeps two instances from running it at once.
/// Trabajo recurrente de Hangfire (UC-214, BR-58): el día 1 de cada mes, 00:00 UTC, pide a Facturación la cuota mensual de cada miembro con plan. Idempotente (una factura por
/// miembro y mes), así una nueva corrida, una segunda instancia de la API o un día perdido recuperado después nunca cobra dos veces. <c>DisableConcurrentExecution</c> evita que dos instancias lo corran a la vez.
/// </summary>
internal sealed partial class MonthlyFeeJob(ISender mediator, TimeProvider clock, ILogger<MonthlyFeeJob> logger)
{
    public const string RecurringId = "issue-monthly-fees";

    [DisableConcurrentExecution(timeoutInSeconds: 60)]
    [AutomaticRetry(Attempts = 3)]
    public async Task RunAsync(CancellationToken ct)
    {
        var result = await mediator.Send(new IssueMonthlyFeesCommand(IssueMonthlyFeesHandler.PeriodOf(clock.GetUtcNow())), ct).ConfigureAwait(false);
        LogIssued(logger, result.Requested, result.Period);
    }

    [LoggerMessage(Level = LogLevel.Information, Message = "Asked Billing for {Requested} monthly fees of {Period}")]
    private static partial void LogIssued(ILogger logger, int requested, string period);
}
