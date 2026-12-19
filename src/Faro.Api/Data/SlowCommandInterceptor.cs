using System.Data.Common;
using Microsoft.EntityFrameworkCore.Diagnostics;

namespace Faro.Api.Data;

/// <summary>
/// Logs every SQL command slower than a threshold (UC-223), with its duration and the first line of the text, never the parameter
/// values (they can hold personal data). It lets a slow query show up in the logs before anyone asks for a plan.
/// Registra cada comando SQL más lento que un umbral (UC-223), con su duración y la primera línea del texto, nunca los valores de
/// los parámetros (pueden tener datos personales). Hace que una consulta lenta aparezca en los logs antes de pedir un plan.
/// </summary>
internal sealed partial class SlowCommandInterceptor(ILogger<SlowCommandInterceptor> logger, TimeSpan threshold) : DbCommandInterceptor
{
    public override DbDataReader ReaderExecuted(DbCommand command, CommandExecutedEventData eventData, DbDataReader result)
    {
        Check(command, eventData);
        return result;
    }

    public override ValueTask<DbDataReader> ReaderExecutedAsync(DbCommand command, CommandExecutedEventData eventData, DbDataReader result, CancellationToken cancellationToken = default)
    {
        Check(command, eventData);
        return ValueTask.FromResult(result);
    }

    public override int NonQueryExecuted(DbCommand command, CommandExecutedEventData eventData, int result)
    {
        Check(command, eventData);
        return result;
    }

    public override ValueTask<int> NonQueryExecutedAsync(DbCommand command, CommandExecutedEventData eventData, int result, CancellationToken cancellationToken = default)
    {
        Check(command, eventData);
        return ValueTask.FromResult(result);
    }

    [LoggerMessage(EventId = 7001, Level = LogLevel.Warning, Message = "Slow SQL command: {ElapsedMs} ms (threshold {ThresholdMs} ms): {Sql}")]
    private static partial void LogSlow(ILogger logger, double elapsedMs, double thresholdMs, string sql);

    private void Check(DbCommand command, CommandExecutedEventData eventData)
    {
        if (eventData.Duration < threshold)
        {
            return;
        }

        var first = command.CommandText
            .Split('\n', StringSplitOptions.RemoveEmptyEntries)
            .FirstOrDefault(l => !l.StartsWith(TenantSessionInterceptor.Marker, StringComparison.Ordinal)) ?? string.Empty;
        LogSlow(logger, eventData.Duration.TotalMilliseconds, threshold.TotalMilliseconds, first.Trim());
    }
}
