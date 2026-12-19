using System.Net.Http.Json;
using Microsoft.Data.SqlClient;
using Microsoft.EntityFrameworkCore;
using Shouldly;

namespace Faro.Api.Tests;

/// <summary>
/// UC-222 (row-level security) and UC-223 (slow commands). The proof that matters: with the EF global filter OFF
/// (IgnoreQueryFilters) and even raw SQL, SQL Server itself hides the other tenant's rows.
/// UC-222 (seguridad por fila) y UC-223 (comandos lentos). La prueba que importa: con el filtro global de EF APAGADO
/// (IgnoreQueryFilters) y hasta con SQL crudo, SQL Server mismo oculta las filas del otro tenant.
/// </summary>
public sealed class RowLevelSecurityTests
{
    [Fact]
    public async Task The_database_hides_other_tenants_even_without_the_ef_filter()
    {
        using var factory = new ApiFactory();
        using var http = factory.CreateClient();
        var a = await factory.SeedAsync(http);
        var b = await factory.SeedAsync(http);
        (await http.PostAsJsonAsync($"{a.Url}/bookings", ApiFactory.Booking(a, a.Room, a.Member, 10), ApiFactory.Json)).EnsureSuccessStatusCode();

        // EF filter off: tenant B still sees none of A's rows, in any tenant table.
        // Filtro de EF apagado: B sigue sin ver filas de A, en ninguna tabla con tenant.
        (await factory.InDbAsync(b.Tenant, db => db.Bookings.IgnoreQueryFilters().CountAsync(x => x.TenantId == new TenantId(a.Tenant)))).ShouldBe(0);
        (await factory.InDbAsync(b.Tenant, db => db.Spaces.IgnoreQueryFilters().CountAsync(x => x.TenantId == new TenantId(a.Tenant)))).ShouldBe(0);
        (await factory.InDbAsync(b.Tenant, db => db.Members.IgnoreQueryFilters().CountAsync(x => x.TenantId == new TenantId(a.Tenant)))).ShouldBe(0);
        (await factory.InDbAsync(a.Tenant, db => db.Bookings.IgnoreQueryFilters().CountAsync())).ShouldBe(1);
    }

    [Fact]
    public async Task Raw_sql_without_a_tenant_sees_nothing_and_with_one_sees_only_that_tenant()
    {
        using var factory = new ApiFactory();
        using var http = factory.CreateClient();
        var a = await factory.SeedAsync(http);
        var b = await factory.SeedAsync(http);

        await using var conn = new SqlConnection(factory.ConnectionString);
        await conn.OpenAsync();
        (await Count(conn, "SELECT COUNT(*) FROM tenants.Spaces")).ShouldBe(0); // no session context: fail closed

        await Run(conn, $"EXEC sp_set_session_context N'TenantId', '{a.Tenant}'");
        var own = await Count(conn, "SELECT COUNT(*) FROM tenants.Spaces");
        own.ShouldBeGreaterThan(0);
        (await Count(conn, $"SELECT COUNT(*) FROM tenants.Spaces WHERE TenantId = '{b.Tenant}'")).ShouldBe(0);

        await Run(conn, "EXEC sp_set_session_context N'TenantId', NULL; EXEC sp_set_session_context N'CrossTenant', 1");
        (await Count(conn, "SELECT COUNT(*) FROM tenants.Spaces")).ShouldBeGreaterThan(own);
    }

    [Fact]
    public async Task The_database_blocks_writing_a_row_for_another_tenant()
    {
        using var factory = new ApiFactory();
        using var http = factory.CreateClient();
        var a = await factory.SeedAsync(http);
        var b = await factory.SeedAsync(http);

        await using var conn = new SqlConnection(factory.ConnectionString);
        await conn.OpenAsync();
        await Run(conn, $"EXEC sp_set_session_context N'TenantId', '{b.Tenant}'");

        // Tenant B tries to insert a plan that belongs to tenant A: the BLOCK predicate refuses it.
        // B intenta insertar un plan de A: el predicado BLOCK lo rechaza.
        var ex = await Should.ThrowAsync<SqlException>(() => Run(conn,
            $"INSERT INTO tenants.Plans (Id, TenantId, Name, MonthlyPrice, IncludedRoomHours, DiscountRate) VALUES (NEWID(), '{a.Tenant}', N'x', 1, 1, 0)"));
        ex.Number.ShouldBe(33504); // RLS block / bloqueo de RLS
    }

    [Fact]
    public async Task The_sweeper_still_runs_across_tenants()
    {
        using var factory = new ApiFactory();
        using var http = factory.CreateClient();
        await factory.SeedAsync(http);
        await factory.SeedAsync(http);

        // The jobs mark themselves cross-tenant; without it RLS would hide every row and the sweep would do nothing.
        // Los jobs se marcan entre-tenants; sin eso RLS ocultaría todo y el barrido no haría nada.
        var swept = await factory.InDbAsync(Guid.Empty, async db =>
        {
            db.UseCrossTenant();
            return await db.Tenants.IgnoreQueryFilters().CountAsync();
        });
        swept.ShouldBeGreaterThanOrEqualTo(2);
    }

    [System.Diagnostics.CodeAnalysis.SuppressMessage("Security", "CA2100:Review SQL queries for security vulnerabilities", Justification = "Test helper: SQL built from seeded GUIDs, never user input. / Ayudante de prueba: SQL armado con GUID sembrados, nunca entrada del usuario.")]
    private static async Task<int> Count(SqlConnection conn, string sql)
    {
        await using var cmd = new SqlCommand(sql, conn);
        return (int)(await cmd.ExecuteScalarAsync())!;
    }

    [System.Diagnostics.CodeAnalysis.SuppressMessage("Security", "CA2100:Review SQL queries for security vulnerabilities", Justification = "Test helper: SQL built from seeded GUIDs, never user input. / Ayudante de prueba: SQL armado con GUID sembrados, nunca entrada del usuario.")]
    private static async Task Run(SqlConnection conn, string sql)
    {
        await using var cmd = new SqlCommand(sql, conn);
        await cmd.ExecuteNonQueryAsync();
    }
}
