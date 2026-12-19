using System.Net;
using System.Net.Http.Json;
using Microsoft.Data.SqlClient;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Diagnostics;
using Shouldly;

namespace Faro.Api.Tests;

/// <summary>
/// UC-30 and UC-34: real concurrency against real SQL Server. 50 simultaneous requests, one booking; a deadlock
/// reproduced and fixed; an N+1 reproduced and fixed.
/// UC-30 y UC-34: concurrencia real contra SQL Server real. 50 pedidos simultáneos, una reserva; un deadlock
/// reproducido y arreglado; un N+1 reproducido y arreglado.
/// </summary>
public sealed class ConcurrencyTests : IDisposable
{
    private readonly ApiFactory _factory = new();
    private readonly HttpClient _http;

    public ConcurrencyTests() => _http = _factory.CreateClient();

    public void Dispose()
    {
        _http.Dispose();
        _factory.Dispose();
    }

    [Fact]
    public async Task Fifty_simultaneous_requests_for_one_slot_create_exactly_one_booking()
    {
        var s = await _factory.SeedAsync(_http);
        var members = new List<Guid>();
        for (var i = 0; i < 50; i++)
        {
            members.Add((await ApiFactory.PostAsync<IdOnly>(_http, $"{s.Url}/members", new { name = $"Miembro {i}", email = $"m{i}@example.test" })).Id);
        }

        var responses = await Task.WhenAll(members.Select(m =>
            _http.PostAsJsonAsync($"{s.Url}/bookings", ApiFactory.Booking(s, s.Room, m, 10), ApiFactory.Json)));

        responses.Count(r => r.StatusCode == HttpStatusCode.Created).ShouldBe(1);
        responses.Count(r => r.StatusCode == HttpStatusCode.Conflict).ShouldBe(49);
        var stored = await _factory.InDbAsync(s.Tenant, db => db.Bookings.CountAsync());
        stored.ShouldBe(1);
    }

    [Fact]
    public async Task Fifty_simultaneous_requests_from_one_member_create_one_booking_and_stay_consistent()
    {
        var s = await _factory.SeedAsync(_http);

        var responses = await Task.WhenAll(Enumerable.Range(0, 50).Select(_ =>
            _http.PostAsJsonAsync($"{s.Url}/bookings", ApiFactory.Booking(s, s.Room, s.Member, 11), ApiFactory.Json)));

        responses.Count(r => r.StatusCode == HttpStatusCode.Created).ShouldBe(1);
        responses.ShouldAllBe(r => r.StatusCode == HttpStatusCode.Created || r.StatusCode == HttpStatusCode.Conflict);
    }

    [Fact]
    public async Task Deadlock_is_reproduced_with_opposite_lock_order_and_fixed_with_a_fixed_order()
    {
        var s = await _factory.SeedAsync(_http);
        var (a, b) = (s.Room, s.Booth);

        // Reproduce: one transaction locks A then B, the other B then A. SQL Server kills one (error 1205).
        // Reproducir: una transacción bloquea A y luego B, la otra B y luego A. SQL Server mata a una (error 1205).
        var broken = await RunPairAsync([a, b], [b, a]);
        broken.Count(e => e == 1205).ShouldBe(1);

        // Fix: both take the locks in the same order (what FaroDbContext.LockAsync does): nobody dies.
        // Arreglo: ambas toman los bloqueos en el mismo orden (lo que hace FaroDbContext.LockAsync): nadie muere.
        var fixedRun = await RunPairAsync([a, b], [a, b]);
        fixedRun.ShouldAllBe(e => e == 0);
    }

    [Fact]
    public async Task N_plus_one_is_reproduced_with_a_loop_and_fixed_with_one_projection()
    {
        var s = await _factory.SeedAsync(_http);
        for (var h = 9; h < 14; h++)
        {
            (await _http.PostAsJsonAsync($"{s.Url}/bookings", ApiFactory.Booking(s, s.Booth, s.Member, h), ApiFactory.Json)).EnsureSuccessStatusCode();
        }

        var counter = new CommandCounter();
        var options = new DbContextOptionsBuilder<Data.FaroDbContext>().UseSqlServer(_factory.ConnectionString).AddInterceptors(counter, new Data.TenantSessionInterceptor()).Options;
        await using var db = new Data.FaroDbContext(options);
        db.UseTenant(s.Tenant);

        // N+1: one query for the bookings, then one more per booking to read the member name.
        // N+1: una consulta por las reservas y una más por cada reserva para leer el nombre del miembro.
        var bookings = await db.Bookings.AsNoTracking().ToListAsync();
        var naive = new List<string>();
        foreach (var b in bookings)
        {
            naive.Add((await db.Members.AsNoTracking().FirstAsync(m => m.Id == b.MemberId)).Name);
        }

        counter.Count.ShouldBe(1 + bookings.Count);

        // Fix: one join, one round trip. / Arreglo: un join, un viaje a la base.
        counter.Count = 0;
        var fixedNames = await db.Bookings.AsNoTracking()
            .Join(db.Members, b => b.MemberId, m => m.Id, (b, m) => m.Name)
            .ToListAsync();
        counter.Count.ShouldBe(1);
        fixedNames.Count.ShouldBe(naive.Count);
    }

    private async Task<List<int>> RunPairAsync(SpaceId[] first, SpaceId[] second) => await RunPairAsync(
        [.. first.Select(x => x.Value)], [.. second.Select(x => x.Value)]);

    private async Task<List<int>> RunPairAsync(Guid[] first, Guid[] second)
    {
        using var barrier = new Barrier(2);
        var results = await Task.WhenAll(Task.Run(() => Worker(first, barrier)), Task.Run(() => Worker(second, barrier)));
        return [.. results];
    }

    // Returns 0 when it commits, or the SQL error number when it dies. / Devuelve 0 si confirma, o el número de error SQL si muere.
    private int Worker(Guid[] order, Barrier barrier)
    {
        using var conn = new SqlConnection(_factory.ConnectionString);
        conn.Open();
        // Raw SQL has no tenant: say it is cross-tenant work so row-level security (UC-222) lets the rows through. / SQL crudo no tiene tenant: se declara trabajo entre tenants para que RLS (UC-222) deje pasar las filas.
        using (var setup = conn.CreateCommand())
        {
            setup.CommandText = "EXEC sp_set_session_context N'CrossTenant', 1";
            setup.ExecuteNonQuery();
        }

        using var tx = conn.BeginTransaction();
        try
        {
            for (var i = 0; i < order.Length; i++)
            {
                using var cmd = conn.CreateCommand();
                cmd.Transaction = tx;
                cmd.CommandText = "UPDATE tenants.Spaces SET Name = Name WHERE Id = @id";
                cmd.Parameters.AddWithValue("@id", order[i]);
                cmd.ExecuteNonQuery();
                if (i == 0)
                {
                    barrier.SignalAndWait(TimeSpan.FromSeconds(10)); // both hold their first lock before asking for the second
                }
            }

            tx.Commit();
            return 0;
        }
        catch (SqlException ex)
        {
            tx.Rollback();
            return ex.Number;
        }
    }

    private sealed class CommandCounter : DbCommandInterceptor
    {
        public int Count { get; set; }

        public override ValueTask<InterceptionResult<System.Data.Common.DbDataReader>> ReaderExecutingAsync(
            System.Data.Common.DbCommand command, CommandEventData eventData, InterceptionResult<System.Data.Common.DbDataReader> result, CancellationToken cancellationToken = default)
        {
            Count++;
            return base.ReaderExecutingAsync(command, eventData, result, cancellationToken);
        }
    }
}
