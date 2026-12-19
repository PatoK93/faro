using Faro.Api.Infrastructure;
using Faro.Mediation;
using Microsoft.Extensions.Options;

namespace Faro.Api.Services;

/// <summary>
/// Background task: expires Pending bookings nobody confirmed (BR-09) and marks No-show the Confirmed ones nobody checked in (BR-11).
/// A hosted service is a singleton, so it opens a scope per tick to send the command through the scoped mediator.
/// Tarea en segundo plano: vence reservas Pendientes que nadie confirmó (BR-09) y marca No-show las Confirmadas sin check-in (BR-11).
/// Un servicio hospedado es singleton, así que abre un scope por vuelta para enviar el comando por el mediador scoped.
/// </summary>
internal sealed partial class PendingBookingSweeper(
    IServiceScopeFactory scopes,
    TimeProvider clock,
    IOptions<ExpirationOptions> options,
    ILogger<PendingBookingSweeper> logger) : BackgroundService
{
    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        using var timer = new PeriodicTimer(TimeSpan.FromSeconds(options.Value.SweepSeconds), clock);
        try
        {
            while (await timer.WaitForNextTickAsync(stoppingToken).ConfigureAwait(false))
            {
                await SweepAsync(stoppingToken).ConfigureAwait(false);
            }
        }
        catch (OperationCanceledException)
        {
            // Normal shutdown. / Apagado normal.
        }
    }

    private async Task SweepAsync(CancellationToken ct)
    {
        try
        {
            using var scope = scopes.CreateScope();
            var result = await scope.ServiceProvider.GetRequiredService<ISender>().Send(new SweepOverdueCommand(), ct).ConfigureAwait(false);
            if (result.Expired > 0 || result.NoShows > 0)
            {
                LogSwept(logger, result.Expired, result.NoShows);
            }
        }
#pragma warning disable CA1031 // A failed sweep must not kill the loop; it is logged and retried next tick. / Una vuelta fallida no debe matar el ciclo: se registra y se reintenta.
        catch (Exception ex) when (!ct.IsCancellationRequested)
#pragma warning restore CA1031
        {
            LogFailed(logger, ex);
        }
    }

    [LoggerMessage(Level = LogLevel.Information, Message = "Expired {Expired} pending bookings and marked {NoShows} no-shows")]
    private static partial void LogSwept(ILogger logger, int expired, int noShows);

    [LoggerMessage(Level = LogLevel.Error, Message = "Pending booking sweep failed")]
    private static partial void LogFailed(ILogger logger, Exception ex);
}
