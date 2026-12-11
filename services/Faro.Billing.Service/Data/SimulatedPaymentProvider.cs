using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;

namespace Faro.Billing.Service.Data;

internal sealed class ProviderOptions
{
    public const string Section = "PaymentProvider";

    /// <summary>
    /// A real provider answers the same to the same idempotency key. Turning this off simulates one that does not: only a test uses it, to prove the
    /// failure test really detects a double charge.
    /// Un proveedor real responde igual a la misma clave de idempotencia. Apagar esto simula uno que no: solo lo usa un test, para probar que la prueba de
    /// falla realmente detecta un doble cobro.
    /// </summary>
    public bool HonorIdempotencyKey { get; set; } = true;
}

/// <summary>A charge recorded at the (fictional) provider. / Un cobro registrado en el proveedor (ficticio).</summary>
internal sealed class ProviderCharge
{
    public long Id { get; set; }

    public Guid PaymentKey { get; set; }

    public decimal Amount { get; set; }

    public string Currency { get; set; } = "";

    public bool Approved { get; set; }

    public string? Reason { get; set; }

    public bool Refunded { get; set; }
}

/// <summary>The provider's own storage, on its own connection: what it charged stays charged even if Faro rolls its transaction back. / El almacenamiento propio del proveedor, en su propia conexión: lo que cobró queda cobrado aunque Faro revierta su transacción.</summary>
internal sealed class ProviderDbContext(DbContextOptions<ProviderDbContext> options) : DbContext(options)
{
    public DbSet<ProviderCharge> Charges => Set<ProviderCharge>();

    /// <summary>Creates the provider's table if missing (it is a simulation of someone else's system, so no migrations). / Crea la tabla del proveedor si falta (simula el sistema de otro, así que sin migraciones).</summary>
    public Task EnsureSchemaAsync(CancellationToken cancellationToken) => Database.ExecuteSqlRawAsync(
        """
        IF SCHEMA_ID('provider') IS NULL EXEC('CREATE SCHEMA provider');
        IF OBJECT_ID('provider.Charges') IS NULL
            CREATE TABLE provider.Charges (
                Id bigint IDENTITY PRIMARY KEY, PaymentKey uniqueidentifier NOT NULL, Amount decimal(18,4) NOT NULL,
                Currency nvarchar(8) NOT NULL, Approved bit NOT NULL, Reason nvarchar(300) NULL, Refunded bit NOT NULL);
        """,
        cancellationToken);

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        ArgumentNullException.ThrowIfNull(modelBuilder);
        modelBuilder.Entity<ProviderCharge>(e =>
        {
            e.ToTable("Charges", "provider");
            e.HasKey(c => c.Id);
            e.HasIndex(c => c.PaymentKey);
            e.Property(c => c.Amount).HasPrecision(18, 4);
            e.Property(c => c.Currency).HasMaxLength(8);
            e.Property(c => c.Reason).HasMaxLength(300);
        });
    }
}

/// <summary>
/// Fictional payment provider (BR-53). The answer depends on the cents of the amount, so a scenario is reproducible: .13 declines, .14 charges but the
/// response is lost (the caller sees a timeout and must ask again with the same key), .15 never answers and charges nothing, anything else approves.
/// Proveedor de pagos ficticio (BR-53). La respuesta depende de los centavos del monto, así el escenario es reproducible: .13 rechaza, .14 cobra pero la
/// respuesta se pierde (quien llama ve un timeout y debe preguntar de nuevo con la misma clave), .15 nunca responde y no cobra, cualquier otro aprueba.
/// </summary>
internal sealed class SimulatedPaymentProvider(ProviderDbContext db, IOptions<ProviderOptions> options) : IPaymentProvider
{
    public async Task<PaymentResult> ChargeAsync(Guid idempotencyKey, decimal amount, string currency, CancellationToken cancellationToken)
    {
        if (options.Value.HonorIdempotencyKey
            && await db.Charges.AsNoTracking().OrderBy(c => c.Id).FirstOrDefaultAsync(c => c.PaymentKey == idempotencyKey, cancellationToken).ConfigureAwait(false) is { } first)
        {
            return new PaymentResult(first.Approved, first.Reason);
        }

        var cents = (int)(Math.Abs(amount) * 100m % 100m);
        if (cents == 15)
        {
            throw new PaymentTimeoutException();
        }

        var declined = cents == 13;
        db.Charges.Add(new ProviderCharge
        {
            PaymentKey = idempotencyKey,
            Amount = amount,
            Currency = currency,
            Approved = !declined,
            Reason = declined ? "Insufficient funds" : null,
        });
        await db.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
        if (cents == 14)
        {
            throw new PaymentTimeoutException("The provider charged but its response was lost.");
        }

        return new PaymentResult(!declined, declined ? "Insufficient funds" : null);
    }

    public async Task<bool> RefundAsync(Guid idempotencyKey, CancellationToken cancellationToken)
    {
        var charges = await db.Charges.Where(c => c.PaymentKey == idempotencyKey && c.Approved && !c.Refunded).ToListAsync(cancellationToken).ConfigureAwait(false);
        foreach (var c in charges)
        {
            c.Refunded = true;
        }

        await db.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
        return charges.Count > 0;
    }

    public Task<int> ChargeCountAsync(Guid idempotencyKey, CancellationToken cancellationToken) =>
        db.Charges.CountAsync(c => c.PaymentKey == idempotencyKey && c.Approved, cancellationToken);
}
