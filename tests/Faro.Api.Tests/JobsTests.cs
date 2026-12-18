using System.Net;
using System.Net.Http.Json;
using Hangfire.Storage;
using Faro.Api.Services;
using Hangfire;
using Microsoft.Extensions.DependencyInjection;
using Shouldly;

namespace Faro.Api.Tests;

/// <summary>
/// UC-204, NFR-107: Hangfire runs the overdue sweep as a recurring job; the dashboard is closed to everyone but platform admins; the sweep is idempotent.
/// UC-204, NFR-107: Hangfire corre el barrido como trabajo recurrente; el tablero está cerrado salvo para administradores de plataforma; el barrido es idempotente.
/// </summary>
public sealed class JobsTests
{
    [Fact]
    public async Task The_overdue_sweep_is_registered_as_a_recurring_job_with_the_configured_cron()
    {
        using var factory = new ApiFactory().With("Jobs:Enabled", "true").With("Jobs:SweepCron", "*/5 * * * *");
        using var http = factory.CreateAnonymousClient();
        (await http.GetAsync("/health/live")).StatusCode.ShouldBe(HttpStatusCode.OK); // forces the host to start / fuerza el arranque del host

        var job = JobStorage.Current.GetConnection().GetRecurringJobs().Single(j => j.Id == OverdueSweepJob.RecurringId);
        job.Cron.ShouldBe("*/5 * * * *");
        job.Job.Type.ShouldBe(typeof(OverdueSweepJob));
    }

    [Fact]
    public async Task The_dashboard_is_closed_to_anonymous_and_to_non_admins_and_open_to_a_platform_admin()
    {
        using var factory = new ApiFactory().With("Jobs:Enabled", "true").With("Jobs:Dashboard", "true");

        using var anonymous = factory.CreateAnonymousClient();
        (await anonymous.GetAsync("/hangfire")).StatusCode.ShouldBe(HttpStatusCode.Unauthorized);

        using var member = factory.CreateMemberClient(Guid.NewGuid());
        (await member.GetAsync("/hangfire")).StatusCode.ShouldBe(HttpStatusCode.Forbidden);

        using var admin = factory.CreateClient();
        (await admin.GetAsync("/hangfire")).StatusCode.ShouldBe(HttpStatusCode.OK);
    }

    [Fact]
    public async Task Running_the_sweep_twice_finds_nothing_the_second_time()
    {
        using var factory = new ApiFactory();
        using var http = factory.CreateClient();
        var s = await factory.SeedAsync(http);
        var created = await http.PostAsJsonAsync($"{s.Url}/bookings", ApiFactory.Booking(s, s.Room, s.Member, 10), ApiFactory.Json);
        created.EnsureSuccessStatusCode();
        factory.Clock.Advance(TimeSpan.FromMinutes(16));

        await factory.SweepNowAsync();
        await factory.SweepNowAsync(); // no exception, no second change / sin excepción ni segundo cambio

        var pending = await factory.InDbAsync(s.Tenant, db => Task.FromResult(db.Bookings.Count(b => b.Status == Faro.Bookings.Domain.BookingStatus.Pending)));
        pending.ShouldBe(0);
    }
}
