using Faro.Api.Data;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;
using Shouldly;

namespace Faro.Api.Tests;

/// <summary>UC-223: slow SQL commands are logged without parameter values. / UC-223: los comandos SQL lentos se registran sin valores de parámetros.</summary>
public sealed class SlowCommandInterceptorTests
{
    [Fact]
    public async Task A_command_over_the_threshold_is_logged_without_parameter_values_and_a_fast_one_is_not()
    {
        using var factory = new ApiFactory();
        using var http = factory.CreateClient();
        var s = await factory.SeedAsync(http);

        var slow = new CaptureLogger();
        var fast = new CaptureLogger();
        var tenant = s.Tenant;

        await RunAsync(factory, slow, TimeSpan.Zero, tenant);
        await RunAsync(factory, fast, TimeSpan.FromHours(1), tenant);

        slow.Messages.ShouldNotBeEmpty();
        slow.Messages.ShouldAllBe(m => m.Contains("Slow SQL command", StringComparison.Ordinal));
        slow.Messages.ShouldAllBe(m => !m.Contains(tenant.ToString(), StringComparison.OrdinalIgnoreCase) && !m.Contains("sp_set_session_context", StringComparison.Ordinal));
        fast.Messages.ShouldBeEmpty();
    }

    private static async Task RunAsync(ApiFactory factory, CaptureLogger logger, TimeSpan threshold, Guid tenant)
    {
        var options = new DbContextOptionsBuilder<FaroDbContext>()
            .UseSqlServer(factory.ConnectionString)
            .AddInterceptors(new TenantSessionInterceptor(), new SlowCommandInterceptor(logger, threshold))
            .Options;
        await using var db = new FaroDbContext(options);
        db.UseTenant(tenant);
        _ = await db.Spaces.CountAsync();
    }

    private sealed class CaptureLogger : ILogger<SlowCommandInterceptor>
    {
        public List<string> Messages { get; } = [];

        public IDisposable? BeginScope<TState>(TState state)
            where TState : notnull => null;

        public bool IsEnabled(LogLevel logLevel) => true;

        public void Log<TState>(LogLevel logLevel, EventId eventId, TState state, Exception? exception, Func<TState, Exception?, string> formatter) =>
            Messages.Add(formatter(state, exception));
    }
}
