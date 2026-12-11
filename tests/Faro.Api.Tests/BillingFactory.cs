using System.Collections.Concurrent;
using Faro.Billing.Service.Data;
using Faro.Messaging;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Data.SqlClient;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Hosting;

namespace Faro.Api.Tests;

/// <summary>
/// Starts the Billing service in memory over its own throwaway database, on the same in-memory broker as the API: two services, two databases, one broker,
/// like production. A test can stop its consumer (to simulate a kill) or script faults inside its handlers.
/// Arranca el servicio de Facturación en memoria sobre su propia base descartable, en el mismo broker en memoria que la API: dos servicios, dos bases, un
/// broker, como en producción. Un test puede detener su consumidor (para simular una muerte) o programar fallas dentro de sus manejadores.
/// </summary>
internal sealed class BillingFactory(IMessageTransport transport, string sqlServer) : WebApplicationFactory<BillingDbContext>
{
    private readonly string _database = "FaroBillingTest_" + Guid.NewGuid().ToString("N");

    public ScriptedFaults Faults { get; } = new();

    /// <summary>False simulates a provider that charges again on a repeated key (only to prove the failure test detects it). / False simula un proveedor que vuelve a cobrar con una clave repetida (solo para probar que la prueba de falla lo detecta).</summary>
    public bool HonorIdempotencyKey { get; init; } = true;

    public string ConnectionString => $"{sqlServer};Database={_database}";

    /// <summary>The consumer of billing.commands, to stop and start like a process dying and coming back. / El consumidor de billing.commands, para detenerlo y arrancarlo como un proceso que muere y vuelve.</summary>
    public IHostedService Consumer => Services.GetServices<IHostedService>().First(s => s.GetType().Name == "QueueConsumerService");

    public async Task<T> InDbAsync<T>(Guid tenant, Func<BillingDbContext, Task<T>> work)
    {
        using var scope = Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<BillingDbContext>();
        db.UseTenant(tenant);
        return await work(db);
    }

    /// <summary>How many times the provider moved money for a key. / Cuántas veces el proveedor movió dinero por una clave.</summary>
    public async Task<int> ChargeCountAsync(Guid key)
    {
        using var scope = Services.CreateScope();
        return await scope.ServiceProvider.GetRequiredService<ProviderDbContext>().Charges.CountAsync(c => c.PaymentKey == key && c.Approved);
    }

    /// <summary>Whether the provider gave a charge back. / Si el proveedor devolvió un cobro.</summary>
    public async Task<bool> RefundedAsync(Guid key)
    {
        using var scope = Services.CreateScope();
        return await scope.ServiceProvider.GetRequiredService<ProviderDbContext>().Charges.AnyAsync(c => c.PaymentKey == key && c.Refunded);
    }

    protected override IHost CreateHost(IHostBuilder builder)
    {
        lock (ApiFactory.HostBuild)
        {
            return base.CreateHost(builder);
        }
    }

    protected override void ConfigureWebHost(IWebHostBuilder builder)
    {
        builder.ConfigureAppConfiguration((_, c) => c.AddInMemoryCollection(new Dictionary<string, string?>
        {
            ["ConnectionStrings:Billing"] = ConnectionString,
            ["ServiceAuth:Key"] = ApiFactory.ServiceKeyForTests,
            ["Messaging:Transport"] = "InMemory",
            ["Messaging:OutboxPollMilliseconds"] = "20",
            ["Messaging:MaxDeliveryCount"] = "5",
            ["Messaging:AdminEndpoints"] = "true",
            ["PaymentProvider:HonorIdempotencyKey"] = HonorIdempotencyKey ? "true" : "false",
            ["Logging:LogLevel:Default"] = "Error",
        }));
        builder.ConfigureTestServices(s =>
        {
            s.RemoveAll<IMessageTransport>();
            s.AddSingleton(transport);
            s.RemoveAll<IFaultInjector>();
            s.AddSingleton<IFaultInjector>(Faults);
        });
    }

    protected override void Dispose(bool disposing)
    {
        base.Dispose(disposing);
        if (disposing)
        {
            SqlConnection.ClearAllPools();
            using var master = new SqlConnection(sqlServer);
            master.Open();
            using var cmd = master.CreateCommand();
#pragma warning disable CA2100 // The name is a GUID we generated, not user input. / El nombre es un GUID generado por nosotros.
            cmd.CommandText = $"IF DB_ID('{_database}') IS NOT NULL BEGIN ALTER DATABASE [{_database}] SET SINGLE_USER WITH ROLLBACK IMMEDIATE; DROP DATABASE [{_database}]; END";
#pragma warning restore CA2100
            cmd.ExecuteNonQuery();
        }
    }
}

/// <summary>A process that dies in the middle of a handler. / Un proceso que muere en medio de un manejador.</summary>
internal sealed class SimulatedCrashException : Exception
{
    public SimulatedCrashException()
        : base("Simulated crash")
    {
    }

    public SimulatedCrashException(string point)
        : base($"Simulated crash at {point}")
    {
    }

    public SimulatedCrashException(string point, Exception innerException)
        : base($"Simulated crash at {point}", innerException)
    {
    }
}

/// <summary>Fault injector driven by tests: rules by named point, counting each visit. / Inyector de fallas manejado por tests: reglas por punto con nombre, contando cada visita.</summary>
internal sealed class ScriptedFaults : IFaultInjector
{
    private readonly ConcurrentDictionary<string, Func<int, ValueTask>> _rules = new();
    private readonly ConcurrentDictionary<string, int> _hits = new();

    public int Hits(string point) => _hits.GetValueOrDefault(point);

    /// <summary>Runs <paramref name="rule"/> with the visit number (1, 2, ...) each time the handler reaches the point. / Corre <paramref name="rule"/> con el número de visita (1, 2, ...) cada vez que el manejador llega al punto.</summary>
    public void On(string point, Func<int, ValueTask> rule) => _rules[point] = rule;

    /// <summary>The first <paramref name="times"/> visits crash. / Las primeras <paramref name="times"/> visitas se caen.</summary>
    public void CrashFirst(string point, int times) => On(point, n => n <= times ? throw new SimulatedCrashException(point) : ValueTask.CompletedTask);

    public void Clear() => _rules.Clear();

    public ValueTask AtAsync(string point, CancellationToken cancellationToken)
    {
        var n = _hits.AddOrUpdate(point, 1, (_, v) => v + 1);
        return _rules.TryGetValue(point, out var rule) ? rule(n) : ValueTask.CompletedTask;
    }
}

/// <summary>A broker that can go down: while it is, every send fails. / Un broker que puede caerse: mientras lo está, todo envío falla.</summary>
internal sealed class FlakyTransport(IMessageTransport inner) : IMessageTransport
{
    public bool Down { get; set; }

    /// <summary>Messages waiting or in flight in a queue of the underlying in-memory broker. / Mensajes esperando o en proceso en una cola del broker en memoria subyacente.</summary>
    public int Pending(string queue) => ((InMemoryTransport)inner).Pending(queue);

    public Task SendAsync(string queue, MessageEnvelope envelope, CancellationToken cancellationToken) =>
        Down ? throw new InvalidOperationException("The broker is down.") : inner.SendAsync(queue, envelope, cancellationToken);

    public Task<IAsyncDisposable> StartConsumerAsync(string queue, MessageHandler handler, ConsumerOptions options, CancellationToken cancellationToken) =>
        inner.StartConsumerAsync(queue, handler, options, cancellationToken);

    public Task<IReadOnlyList<DeadLetter>> PeekDeadLettersAsync(string queue, int max, CancellationToken cancellationToken) => inner.PeekDeadLettersAsync(queue, max, cancellationToken);

    public Task<int> ReplayDeadLettersAsync(string queue, int max, CancellationToken cancellationToken) => inner.ReplayDeadLettersAsync(queue, max, cancellationToken);
}
