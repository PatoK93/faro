using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Faro.Api.Data.Migrations
{
    /// <summary>
    /// UC-222: row-level security on every tenant table. The predicate reads SESSION_CONTEXT('TenantId'), set by
    /// TenantSessionInterceptor; 'CrossTenant' = 1 lets the jobs through. Outbox, inbox and Hangfire tables are not covered on purpose (ADR-033).
    /// UC-222: seguridad por fila en cada tabla con tenant. El predicado lee SESSION_CONTEXT('TenantId'), fijado por
    /// TenantSessionInterceptor; 'CrossTenant' = 1 deja pasar a los jobs. Outbox, inbox y las tablas de Hangfire no se cubren a propósito (ADR-033).
    /// </summary>
    public partial class RowLevelSecurity : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql("CREATE SCHEMA [security]");
            migrationBuilder.Sql(@"
CREATE FUNCTION [security].[TenantPredicate](@TenantId uniqueidentifier)
RETURNS TABLE
WITH SCHEMABINDING
AS
RETURN SELECT 1 AS Allowed
WHERE @TenantId = TRY_CAST(SESSION_CONTEXT(N'TenantId') AS uniqueidentifier)
   OR TRY_CAST(SESSION_CONTEXT(N'CrossTenant') AS int) = 1");
            migrationBuilder.Sql(@"
CREATE SECURITY POLICY [security].[TenantPolicy]
                ADD FILTER PREDICATE [security].[TenantPredicate]([Id]) ON [tenants].[Tenants],
                ADD BLOCK PREDICATE [security].[TenantPredicate]([Id]) ON [tenants].[Tenants] AFTER INSERT,
                ADD BLOCK PREDICATE [security].[TenantPredicate]([Id]) ON [tenants].[Tenants] AFTER UPDATE,
                ADD FILTER PREDICATE [security].[TenantPredicate]([TenantId]) ON [tenants].[Locations],
                ADD BLOCK PREDICATE [security].[TenantPredicate]([TenantId]) ON [tenants].[Locations] AFTER INSERT,
                ADD BLOCK PREDICATE [security].[TenantPredicate]([TenantId]) ON [tenants].[Locations] AFTER UPDATE,
                ADD FILTER PREDICATE [security].[TenantPredicate]([TenantId]) ON [tenants].[Spaces],
                ADD BLOCK PREDICATE [security].[TenantPredicate]([TenantId]) ON [tenants].[Spaces] AFTER INSERT,
                ADD BLOCK PREDICATE [security].[TenantPredicate]([TenantId]) ON [tenants].[Spaces] AFTER UPDATE,
                ADD FILTER PREDICATE [security].[TenantPredicate]([TenantId]) ON [tenants].[Plans],
                ADD BLOCK PREDICATE [security].[TenantPredicate]([TenantId]) ON [tenants].[Plans] AFTER INSERT,
                ADD BLOCK PREDICATE [security].[TenantPredicate]([TenantId]) ON [tenants].[Plans] AFTER UPDATE,
                ADD FILTER PREDICATE [security].[TenantPredicate]([TenantId]) ON [tenants].[PromoCodes],
                ADD BLOCK PREDICATE [security].[TenantPredicate]([TenantId]) ON [tenants].[PromoCodes] AFTER INSERT,
                ADD BLOCK PREDICATE [security].[TenantPredicate]([TenantId]) ON [tenants].[PromoCodes] AFTER UPDATE,
                ADD FILTER PREDICATE [security].[TenantPredicate]([TenantId]) ON [tenants].[Members],
                ADD BLOCK PREDICATE [security].[TenantPredicate]([TenantId]) ON [tenants].[Members] AFTER INSERT,
                ADD BLOCK PREDICATE [security].[TenantPredicate]([TenantId]) ON [tenants].[Members] AFTER UPDATE,
                ADD FILTER PREDICATE [security].[TenantPredicate]([TenantId]) ON [bookings].[Bookings],
                ADD BLOCK PREDICATE [security].[TenantPredicate]([TenantId]) ON [bookings].[Bookings] AFTER INSERT,
                ADD BLOCK PREDICATE [security].[TenantPredicate]([TenantId]) ON [bookings].[Bookings] AFTER UPDATE,
                ADD FILTER PREDICATE [security].[TenantPredicate]([TenantId]) ON [bookings].[IdempotencyRecords],
                ADD BLOCK PREDICATE [security].[TenantPredicate]([TenantId]) ON [bookings].[IdempotencyRecords] AFTER INSERT,
                ADD BLOCK PREDICATE [security].[TenantPredicate]([TenantId]) ON [bookings].[IdempotencyRecords] AFTER UPDATE,
                ADD FILTER PREDICATE [security].[TenantPredicate]([TenantId]) ON [notifications].[Notifications],
                ADD BLOCK PREDICATE [security].[TenantPredicate]([TenantId]) ON [notifications].[Notifications] AFTER INSERT,
                ADD BLOCK PREDICATE [security].[TenantPredicate]([TenantId]) ON [notifications].[Notifications] AFTER UPDATE
WITH (STATE = ON, SCHEMABINDING = ON)");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql("DROP SECURITY POLICY [security].[TenantPolicy]");
            migrationBuilder.Sql("DROP FUNCTION [security].[TenantPredicate]");
            migrationBuilder.Sql("DROP SCHEMA [security]");
        }
    }
}
