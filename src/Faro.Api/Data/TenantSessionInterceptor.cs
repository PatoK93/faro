using System.Data.Common;
using Microsoft.Data.SqlClient;
using Microsoft.EntityFrameworkCore.Diagnostics;

namespace Faro.Api.Data;

/// <summary>
/// Second isolation layer (UC-222): before every command it puts the context's tenant in SQL Server's SESSION_CONTEXT, where the
/// row-level security policy reads it. With no tenant and no cross-tenant mark nothing is set and the database returns no rows
/// (fail closed), the same as the EF global filter. It sets the value per command, not per connection, because a context can
/// change tenant while its connection stays open and pooled connections are reset between uses.
/// Segunda capa de aislamiento (UC-222): antes de cada comando pone el tenant del contexto en SESSION_CONTEXT de SQL Server,
/// donde lo lee la política de seguridad por fila. Sin tenant ni marca entre-tenants no se fija nada y la base no devuelve filas
/// (falla cerrado), igual que el filtro global de EF. Lo fija por comando y no por conexión: un contexto puede cambiar de tenant
/// con la conexión abierta y las conexiones del pool se reinician entre usos.
/// </summary>
internal sealed class TenantSessionInterceptor : DbCommandInterceptor
{
    internal const string Marker = "EXEC sp_set_session_context";

    private const string Prefix =
        "EXEC sp_set_session_context N'TenantId', @__rls_tenant, @read_only = 0; EXEC sp_set_session_context N'CrossTenant', @__rls_cross, @read_only = 0;\n";

    public override InterceptionResult<DbDataReader> ReaderExecuting(DbCommand command, CommandEventData eventData, InterceptionResult<DbDataReader> result)
    {
        Apply(command, eventData);
        return result;
    }

    public override ValueTask<InterceptionResult<DbDataReader>> ReaderExecutingAsync(DbCommand command, CommandEventData eventData, InterceptionResult<DbDataReader> result, CancellationToken cancellationToken = default)
    {
        Apply(command, eventData);
        return ValueTask.FromResult(result);
    }

    public override InterceptionResult<int> NonQueryExecuting(DbCommand command, CommandEventData eventData, InterceptionResult<int> result)
    {
        Apply(command, eventData);
        return result;
    }

    public override ValueTask<InterceptionResult<int>> NonQueryExecutingAsync(DbCommand command, CommandEventData eventData, InterceptionResult<int> result, CancellationToken cancellationToken = default)
    {
        Apply(command, eventData);
        return ValueTask.FromResult(result);
    }

    public override InterceptionResult<object> ScalarExecuting(DbCommand command, CommandEventData eventData, InterceptionResult<object> result)
    {
        Apply(command, eventData);
        return result;
    }

    public override ValueTask<InterceptionResult<object>> ScalarExecutingAsync(DbCommand command, CommandEventData eventData, InterceptionResult<object> result, CancellationToken cancellationToken = default)
    {
        Apply(command, eventData);
        return ValueTask.FromResult(result);
    }

    [System.Diagnostics.CodeAnalysis.SuppressMessage("Security", "CA2100:Review SQL queries for security vulnerabilities", Justification = "The prefix is a constant; the tenant travels as a parameter and the rest of the text is the command EF already built. / El prefijo es constante; el tenant viaja como parámetro y el resto del texto es el comando que EF ya armó.")]
    private static void Apply(DbCommand command, CommandEventData eventData)
    {
        // Migration commands (CREATE SCHEMA and the like) must stay the first statement of their batch. / Los comandos de migración (CREATE SCHEMA y similares) deben seguir siendo la primera sentencia de su lote.
        if (eventData.Context is not FaroDbContext db || eventData.CommandSource == CommandSource.Migrations || command.CommandText.StartsWith(Marker, StringComparison.Ordinal))
        {
            return;
        }

        var tenant = db.CurrentTenant.Value;
        command.Parameters.Add(new SqlParameter("@__rls_tenant", System.Data.SqlDbType.UniqueIdentifier) { Value = tenant == Guid.Empty ? DBNull.Value : tenant });
        command.Parameters.Add(new SqlParameter("@__rls_cross", System.Data.SqlDbType.Int) { Value = db.CrossTenant ? 1 : 0 });
        command.CommandText = Prefix + command.CommandText;
    }
}
