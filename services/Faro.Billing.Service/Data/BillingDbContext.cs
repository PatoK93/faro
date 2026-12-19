using Faro.Messaging;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.ChangeTracking;
using Microsoft.EntityFrameworkCore.Storage.ValueConversion;

namespace Faro.Billing.Service.Data;

/// <summary>
/// The Billing service's own database (not the monolith's): invoices, payment attempts, numbering and the messaging tables. Every tenant table has a
/// global query filter, as in the monolith (BR-40).
/// La base propia del servicio de Facturación (no la del monolito): facturas, intentos de pago, numeración y las tablas de mensajería. Toda tabla de tenant
/// lleva un filtro global de consulta, igual que en el monolito (BR-40).
/// </summary>
internal sealed class BillingDbContext(DbContextOptions<BillingDbContext> options) : DbContext(options), IBillingDb
{
    public TenantId CurrentTenant { get; private set; }

    public DbSet<Invoice> Invoices => Set<Invoice>();

    public DbSet<PaymentAttempt> PaymentAttempts => Set<PaymentAttempt>();

    public DbSet<CreditNote> CreditNotes => Set<CreditNote>();

    public DbSet<InvoiceCounter> InvoiceCounters => Set<InvoiceCounter>();

    public DbSet<OutboxMessage> Outbox => Set<OutboxMessage>();

    public DbSet<InboxMessage> Inbox => Set<InboxMessage>();

    public void UseTenant(Guid tenantId) => CurrentTenant = new TenantId(tenantId);

    /// <summary>Billing has its own database without row-level security; nothing to mark. / Facturación tiene su propia base sin seguridad por fila; no hay nada que marcar.</summary>
    public void UseCrossTenant()
    {
    }

    public async Task<string> NextInvoiceNumberAsync(string series, CancellationToken cancellationToken)
    {
        var tenant = CurrentTenant.Value;
        var last = await Database
            .SqlQuery<long>($"SELECT Last AS [Value] FROM billing.InvoiceCounters WITH (UPDLOCK, HOLDLOCK) WHERE TenantId = {tenant} AND Series = {series}")
            .ToListAsync(cancellationToken).ConfigureAwait(false);
        if (last.Count == 0)
        {
            await Database.ExecuteSqlAsync($"INSERT INTO billing.InvoiceCounters (TenantId, Series, Last) VALUES ({tenant}, {series}, 1)", cancellationToken).ConfigureAwait(false);
            return Format(series, 1);
        }

        await Database.ExecuteSqlAsync($"UPDATE billing.InvoiceCounters SET Last = Last + 1 WHERE TenantId = {tenant} AND Series = {series}", cancellationToken).ConfigureAwait(false);
        return Format(series, last[0] + 1);
    }

    protected override void ConfigureConventions(ModelConfigurationBuilder configurationBuilder)
    {
        ArgumentNullException.ThrowIfNull(configurationBuilder);
        configurationBuilder.Properties<TenantId>().HaveConversion<TenantIdConverter>();
        configurationBuilder.Properties<decimal>().HavePrecision(18, 4);
        configurationBuilder.Properties<string>().HaveMaxLength(300);
        configurationBuilder.Properties<Currency>().HaveConversion<string>().HaveMaxLength(8);
        configurationBuilder.Properties<InvoiceStatus>().HaveConversion<string>().HaveMaxLength(20);
        configurationBuilder.Properties<InvoiceKind>().HaveConversion<string>().HaveMaxLength(20);
        configurationBuilder.Properties<PaymentOutcome>().HaveConversion<string>().HaveMaxLength(20);
    }

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        ArgumentNullException.ThrowIfNull(modelBuilder);
        modelBuilder.AddMessaging("billing");
        modelBuilder.Entity<Invoice>(e =>
        {
            e.ToTable("Invoices", "billing");
            e.HasKey(i => i.Id);
            e.Property(i => i.Id).ValueGeneratedNever();
            e.Property(i => i.Kind).HasDefaultValue(InvoiceKind.Booking);
            e.Property(i => i.Period).HasMaxLength(7);
            e.HasIndex(i => new { i.TenantId, i.BookingId }).IsUnique().HasFilter("[BookingId] IS NOT NULL");
            e.HasIndex(i => new { i.TenantId, i.MemberId, i.Period }).IsUnique().HasFilter("[Period] IS NOT NULL"); // BR-58: one fee per member and month / una cuota por miembro y mes
            e.HasIndex(i => new { i.TenantId, i.Number }).IsUnique().HasFilter("[Number] IS NOT NULL");
            e.HasQueryFilter(i => i.TenantId == CurrentTenant);
        });
        modelBuilder.Entity<CreditNote>(e =>
        {
            e.ToTable("CreditNotes", "billing");
            e.HasKey(c => c.Id);
            e.Property(c => c.Id).ValueGeneratedNever();
            e.Property(c => c.Number).HasMaxLength(30);
            e.HasOne<Invoice>().WithMany().HasForeignKey(c => c.InvoiceId).OnDelete(DeleteBehavior.NoAction); // BR-52: linked to the original invoice / vinculada a la factura original
            e.HasIndex(c => c.InvoiceId).IsUnique(); // one credit note per invoice: the repeat of a message cannot issue a second / una nota por factura: la repetición de un mensaje no puede emitir otra
            e.HasIndex(c => new { c.TenantId, c.Number }).IsUnique();
            e.HasIndex(c => new { c.TenantId, c.BookingId });
            e.HasQueryFilter(c => c.TenantId == CurrentTenant);
        });
        modelBuilder.Entity<PaymentAttempt>(e =>
        {
            e.ToTable("PaymentAttempts", "billing");
            e.HasKey(p => p.Id);
            e.Property(p => p.Id).ValueGeneratedNever();
            e.HasIndex(p => p.InvoiceId);
            e.HasQueryFilter(p => p.TenantId == CurrentTenant);
        });
        modelBuilder.Entity<InvoiceCounter>(e =>
        {
            e.ToTable("InvoiceCounters", "billing");
            e.HasKey(c => new { c.TenantId, c.Series });
            e.Property(c => c.Series).HasMaxLength(10);
        });
    }

    private static string Format(string series, long number) => $"{series}-{number:D7}";
}

/// <summary>Maps the typed tenant id to a uniqueidentifier. / Mapea el id tipado de tenant a uniqueidentifier.</summary>
internal sealed class TenantIdConverter() : ValueConverter<TenantId, Guid>(v => v.Value, g => new TenantId(g));
