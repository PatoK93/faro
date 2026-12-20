using System.Text.Json;
using System.Text.Json.Serialization;
using System.Text.Json.Serialization.Metadata;
using Faro.Messaging;
using Faro.Notifications.Application;
using Faro.Notifications.Domain;
using Microsoft.Data.SqlClient;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.ChangeTracking;
using Microsoft.EntityFrameworkCore.Storage.ValueConversion;

namespace Faro.Api.Data;

/// <summary>
/// EF Core mapping of the pure domain (the module Domain folders stay free of EF). Every tenant-owned table carries a global query
/// filter on TenantId (UC-31): a query can only see the tenant set with <see cref="UseTenant"/>, and with none set it
/// sees nothing (fail closed). Cross-tenant work (the sweeper, seeding) opts out with IgnoreQueryFilters.
/// Mapeo EF Core del dominio puro (las carpetas Domain de los módulos no conocen EF). Toda tabla con dueño-tenant lleva un filtro global por
/// TenantId (UC-31): una consulta solo ve el tenant fijado con <see cref="UseTenant"/>, y sin tenant no ve nada
/// (falla cerrado). El trabajo entre tenants (barredor, semilla) se salta el filtro con IgnoreQueryFilters.
/// </summary>
internal sealed class FaroDbContext(DbContextOptions<FaroDbContext> options) : DbContext(options), IBookingsDb, INotificationsDb
{
    // Source-generated metadata first, reflection as the fallback (ADR-043). / Primero los metadatos generados, la reflexión como respaldo.
    internal static readonly JsonSerializerOptions JsonOptions = new(JsonSerializerDefaults.Web)
    {
        Converters = { new JsonStringEnumConverter() },
        TypeInfoResolver = JsonTypeInfoResolver.Combine(FaroJsonContext.Default, new DefaultJsonTypeInfoResolver()),
    };

    public TenantId CurrentTenant { get; private set; }

    /// <summary>True while the context does cross-tenant work (jobs); RLS lets every row through (UC-222). / Verdadero mientras el contexto hace trabajo entre tenants (jobs); RLS deja pasar todas las filas (UC-222).</summary>
    public bool CrossTenant { get; private set; }

    public DbSet<Tenant> Tenants => Set<Tenant>();

    public DbSet<Location> Locations => Set<Location>();

    public DbSet<Space> Spaces => Set<Space>();

    public DbSet<Plan> Plans => Set<Plan>();

    public DbSet<PromoCode> PromoCodes => Set<PromoCode>();

    public DbSet<Member> Members => Set<Member>();

    public DbSet<Booking> Bookings => Set<Booking>();

    public DbSet<IdempotencyRecord> IdempotencyRecords => Set<IdempotencyRecord>();

    public DbSet<BookingFeedRow> BookingFeed => Set<BookingFeedRow>();

    public DbSet<OutboxMessage> Outbox => Set<OutboxMessage>();

    public DbSet<InboxMessage> Inbox => Set<InboxMessage>();

    public DbSet<NotificationRecord> Notifications => Set<NotificationRecord>();

    /// <summary>Scopes this context to one tenant; filters read it per query. / Acota este contexto a un tenant; los filtros lo leen en cada consulta.</summary>
    public void UseTenant(Guid tenantId) => CurrentTenant = new TenantId(tenantId);

    /// <summary>Marks the context as cross-tenant (sweeper, monthly fees). Pair it with IgnoreQueryFilters. / Marca el contexto como entre-tenants (barredor, cuotas). Va junto con IgnoreQueryFilters.</summary>
    public void UseCrossTenant() => CrossTenant = true;

    protected override void ConfigureConventions(ModelConfigurationBuilder b)
    {
        ArgumentNullException.ThrowIfNull(b);
        b.Properties<TenantId>().HaveConversion<IdConverter<TenantId>>();
        b.Properties<LocationId>().HaveConversion<IdConverter<LocationId>>();
        b.Properties<SpaceId>().HaveConversion<IdConverter<SpaceId>>();
        b.Properties<MemberId>().HaveConversion<IdConverter<MemberId>>();
        b.Properties<PlanId>().HaveConversion<IdConverter<PlanId>>();
        b.Properties<BookingId>().HaveConversion<IdConverter<BookingId>>();
        b.Properties<decimal>().HavePrecision(18, 4);
        b.Properties<string>().HaveMaxLength(300);
        b.Properties<Currency>().HaveConversion<string>().HaveMaxLength(8);
        b.Properties<TenantStatus>().HaveConversion<string>().HaveMaxLength(20);
        b.Properties<SpaceType>().HaveConversion<string>().HaveMaxLength(20);
        b.Properties<SpaceStatus>().HaveConversion<string>().HaveMaxLength(20);
        b.Properties<LocationStatus>().HaveConversion<string>().HaveMaxLength(20);
        b.Properties<BookingStatus>().HaveConversion<string>().HaveMaxLength(20);
        b.Properties<PaymentStatus>().HaveConversion<string>().HaveMaxLength(20);
        b.Properties<NotificationKind>().HaveConversion<string>().HaveMaxLength(30);
    }

    protected override void OnModelCreating(ModelBuilder m)
    {
        ArgumentNullException.ThrowIfNull(m);
        m.AddMessaging("bookings");

        m.Entity<Tenant>(e =>
        {
            e.ToTable("Tenants", "tenants");
            e.HasKey(t => t.Id);
            e.Property(t => t.Id).ValueGeneratedNever();
            // Get-only properties are NOT mapped by convention: list them explicitly. / Las propiedades solo-lectura NO se mapean por convención: se listan a mano.
            e.Property(t => t.Name);
            e.Property(t => t.Currency);
            e.Property(t => t.VatRate);
            e.Property(t => t.CleaningBuffer).HasConversion(v => v.Ticks, v => TimeSpan.FromTicks(v));
            e.Property(t => t.CancellationPolicy).HasConversion(JsonConverter<CancellationPolicy>(), JsonComparer<CancellationPolicy>()).HasMaxLength(-1);
            e.HasMany(t => t.Locations).WithOne().HasForeignKey(l => l.TenantId).OnDelete(DeleteBehavior.Cascade);
            e.HasMany(t => t.Spaces).WithOne().HasForeignKey(s => s.TenantId).OnDelete(DeleteBehavior.NoAction);
            e.HasMany(t => t.Plans).WithOne().HasForeignKey(p => p.TenantId).OnDelete(DeleteBehavior.NoAction);
            e.HasMany(t => t.PromoCodes).WithOne().HasForeignKey("TenantId").OnDelete(DeleteBehavior.NoAction);
            e.HasQueryFilter(t => t.Id == CurrentTenant);
        });

        m.Entity<Location>(e =>
        {
            e.ToTable("Locations", "tenants");
            e.HasKey(l => l.Id);
            e.Property(l => l.Id).ValueGeneratedNever();
            e.Property(l => l.TimeZone).HasConversion(z => z.Id, id => TimeZoneInfo.FindSystemTimeZoneById(id)).HasMaxLength(80);
            e.Property(l => l.OpeningHours)
                .HasConversion(
                    h => JsonSerializer.Serialize(h.Days, JsonOptions),
                    s => new OpeningHours(JsonSerializer.Deserialize<Dictionary<DayOfWeek, DailyHours>>(s, JsonOptions)!),
                    new ValueComparer<OpeningHours>(
                        (a, b) => JsonSerializer.Serialize(a!.Days, JsonOptions) == JsonSerializer.Serialize(b!.Days, JsonOptions),
                        h => JsonSerializer.Serialize(h.Days, JsonOptions).GetHashCode(StringComparison.Ordinal),
                        h => new OpeningHours(h.Days)))
                .HasMaxLength(-1);
            e.HasQueryFilter(l => l.TenantId == CurrentTenant);
        });

        m.Entity<Space>(e =>
        {
            e.ToTable("Spaces", "tenants");
            e.HasKey(s => s.Id);
            e.Property(s => s.Id).ValueGeneratedNever();
            e.HasOne<Location>().WithMany().HasForeignKey(s => s.LocationId).OnDelete(DeleteBehavior.NoAction);
            e.Ignore(s => s.IsMeetingRoom);
            e.HasIndex(s => new { s.TenantId, s.LocationId, s.Type });
            e.HasQueryFilter(s => s.TenantId == CurrentTenant);
        });

        m.Entity<Plan>(e =>
        {
            e.ToTable("Plans", "tenants");
            e.HasKey(p => p.Id);
            e.Property(p => p.Id).ValueGeneratedNever();
            // Get-only properties are NOT mapped by convention: list them explicitly. / Las propiedades solo-lectura NO se mapean por convención: se listan a mano.
            e.Property(p => p.Name);
            e.Property(p => p.MonthlyPrice);
            e.Property(p => p.IncludedRoomHours);
            e.Property(p => p.DiscountRate);
            e.Property(p => p.FreeCancellationHours);
            e.HasQueryFilter(p => p.TenantId == CurrentTenant);
        });

        m.Entity<PromoCode>(e =>
        {
            e.ToTable("PromoCodes", "tenants");
            e.Property<TenantId>("TenantId");
            e.HasKey("TenantId", nameof(PromoCode.Code));
            e.Property<byte[]>("RowVersion").IsRowVersion();
            e.Ignore(p => p.HasUsesLeft);
            e.Property(p => p.DiscountRate);
            e.Property(p => p.ValidFrom);
            e.Property(p => p.ValidUntil);
            e.Property(p => p.MaxUses);
            e.HasQueryFilter(p => EF.Property<TenantId>(p, "TenantId") == CurrentTenant);
        });

        m.Entity<Member>(e =>
        {
            e.ToTable("Members", "tenants");
            e.HasKey(x => x.Id);
            e.Property(x => x.Id).ValueGeneratedNever();
            e.Property(x => x.Name);
            e.Property(x => x.Email);
            e.Property(x => x.Document);
            e.HasOne<Tenant>().WithMany().HasForeignKey(x => x.TenantId).OnDelete(DeleteBehavior.NoAction);
            e.HasOne<Plan>().WithMany().HasForeignKey(x => x.PlanId).OnDelete(DeleteBehavior.NoAction);
            e.Property<List<DateTimeOffset>>("_recentNoShows").HasColumnName("RecentNoShows")
                .HasConversion(JsonConverter<List<DateTimeOffset>>(), JsonComparer<List<DateTimeOffset>>()).HasMaxLength(-1);
            e.Property<List<UnblockRecord>>("_unblocks").HasColumnName("Unblocks")
                .HasConversion(JsonConverter<List<UnblockRecord>>(), JsonComparer<List<UnblockRecord>>()).HasMaxLength(-1);
            e.Ignore(x => x.Unblocks);
            e.Property<byte[]>("RowVersion").IsRowVersion();
            e.HasQueryFilter(x => x.TenantId == CurrentTenant);
        });

        m.Entity<Booking>(e =>
        {
            e.ToTable("Bookings", "bookings");
            e.HasKey(b => b.Id);
            e.Property(b => b.Id).ValueGeneratedNever();
            e.HasOne<Tenant>().WithMany().HasForeignKey(b => b.TenantId).OnDelete(DeleteBehavior.NoAction);
            e.Property(b => b.Attendees);
            e.Property(b => b.CreatedAt);
            e.HasOne<Space>().WithMany().HasForeignKey(b => b.SpaceId).OnDelete(DeleteBehavior.NoAction);
            e.HasOne<Member>().WithMany().HasForeignKey(b => b.MemberId).OnDelete(DeleteBehavior.NoAction);
            e.ComplexProperty(b => b.Interval, c =>
            {
                c.Property(i => i.Start).HasColumnName("Start");
                c.Property(i => i.End).HasColumnName("End");
            });
            e.Property(b => b.Price).HasConversion(JsonConverter<PriceBreakdown>(), JsonComparer<PriceBreakdown>()).HasMaxLength(-1);
            e.Property(b => b.Refund)
                .HasConversion(
                    new ValueConverter<RefundDecision?, string>(
                        v => JsonSerializer.Serialize(v, JsonOptions), s => JsonSerializer.Deserialize<RefundDecision>(s, JsonOptions)),
                    JsonComparer<RefundDecision?>())
                .HasMaxLength(-1);
            e.Property<List<StatusChange>>("_history").HasColumnName("History")
                .HasConversion(JsonConverter<List<StatusChange>>(), JsonComparer<List<StatusChange>>()).HasMaxLength(-1);
            e.Ignore(b => b.History);
            e.Ignore(b => b.DomainEvents); // raised in memory, never stored (ADR-035) / se levantan en memoria, nunca se guardan (ADR-035)

            // Persisted computed columns over the JSON price: reports and indexes read them without parsing JSON per row.
            // Columnas calculadas persistidas sobre el precio en JSON: informes e índices las leen sin parsear JSON por fila.
            e.Property<decimal>("PriceTotal").HasComputedColumnSql("CAST(JSON_VALUE([Price], '$.total') AS decimal(18,2))", stored: true);
            e.Property<decimal>("IncludedHours").HasComputedColumnSql("CAST(JSON_VALUE([Price], '$.includedHoursCovered') AS decimal(18,4))", stored: true);
            e.Property<byte[]>("RowVersion").IsRowVersion();
            e.Property(b => b.PromoCode).HasMaxLength(40);
            e.Property(b => b.InvoiceNumber).HasMaxLength(30);

            // Serves availability (space + day) and the member overlap check; see docs/queries.md.
            // Sirve a la disponibilidad (espacio + día) y al chequeo de solapamiento del miembro; ver docs/queries.md.
            e.HasIndex(b => new { b.SpaceId, b.Status }).HasDatabaseName("IX_Bookings_Space");
            e.HasIndex(b => new { b.MemberId, b.Status }).HasDatabaseName("IX_Bookings_Member");
            e.HasIndex(b => new { b.Status, b.ExpiresAt }).HasDatabaseName("IX_Bookings_Status");
            e.HasQueryFilter(b => b.TenantId == CurrentTenant);
        });

        // Read model of the bookings feed (ADR-036): the clustered key is the feed order, so a page is one range seek.
        // Modelo de lectura del listado (ADR-036): la clave agrupada es el orden del listado, así una página es una búsqueda por rango.
        m.Entity<BookingFeedRow>(e =>
        {
            e.ToTable("BookingFeed", "bookings");
            e.HasKey(r => new { r.TenantId, r.Start, r.BookingId });
            e.HasIndex(r => new { r.TenantId, r.MemberId, r.Start }).HasDatabaseName("IX_BookingFeed_Member");
            e.HasQueryFilter(r => r.TenantId == CurrentTenant);
        });

        m.Entity<IdempotencyRecord>(e =>
        {
            e.ToTable("IdempotencyRecords", "bookings");
            e.HasKey(r => new { r.TenantId, r.Key });
            e.Property(r => r.Key).HasMaxLength(200);
            e.Property(r => r.RequestJson).HasMaxLength(-1);
            e.Property(r => r.ResponseJson).HasMaxLength(-1);
            e.HasQueryFilter(r => r.TenantId == CurrentTenant);
        });

        m.Entity<NotificationRecord>(e =>
        {
            e.ToTable("Notifications", "notifications");
            e.HasKey(n => n.Id);
            e.Property(n => n.Id).ValueGeneratedNever();
            e.Property(n => n.Message).HasMaxLength(500);
            e.HasIndex(n => new { n.TenantId, n.BookingId });
            e.HasQueryFilter(n => n.TenantId == CurrentTenant);
        });
    }

    // SQL Server specifics behind the Bookings port. / Lo específico de SQL Server detrás del puerto de Reservas.
    public async Task LockAsync(SpaceId spaceId, MemberId memberId, CancellationToken cancellationToken)
    {
        var tenant = CurrentTenant.Value;
        var space = await Database
            .SqlQuery<int>($"SELECT 1 AS [Value] FROM tenants.Spaces WITH (UPDLOCK, HOLDLOCK) WHERE Id = {spaceId.Value} AND TenantId = {tenant}")
            .ToListAsync(cancellationToken).ConfigureAwait(false);
        if (space.Count == 0)
        {
            throw new DomainException(DomainErrorCode.SpaceNotFound, "BR-40", $"Space {spaceId} does not exist in this tenant.");
        }

        await Database
            .SqlQuery<int>($"SELECT 1 AS [Value] FROM tenants.Members WITH (UPDLOCK, HOLDLOCK) WHERE Id = {memberId.Value} AND TenantId = {tenant}")
            .ToListAsync(cancellationToken).ConfigureAwait(false);
    }

    /// <summary>
    /// Saves the change and projects the bookings feed read model in the same transaction (ADR-036): the read side is never behind the write side.
    /// Guarda el cambio y proyecta el modelo de lectura del listado en la misma transacción (ADR-036): el lado de lectura nunca va atrasado.
    /// </summary>
    public override async Task<int> SaveChangesAsync(bool acceptAllChangesOnSuccess, CancellationToken cancellationToken = default)
    {
        var changes = ChangeTracker.Entries<Booking>()
            .Where(e => e.State is EntityState.Added or EntityState.Modified)
            .Select(e => (e.Entity, e.State == EntityState.Added)).ToList();
        if (changes.Count == 0)
        {
            return await base.SaveChangesAsync(acceptAllChangesOnSuccess, cancellationToken).ConfigureAwait(false);
        }

        // Inside a caller transaction (the serializable ones) the projection joins it; otherwise it opens its own. / Dentro de una transacción de quien llama (las serializables) la proyección se une; si no, abre la suya.
        var own = Database.CurrentTransaction is null ? await Database.BeginTransactionAsync(cancellationToken).ConfigureAwait(false) : null;
        try
        {
            await BookingFeedProjection.ProjectAsync(BookingFeed, changes, cancellationToken).ConfigureAwait(false);
            var saved = await base.SaveChangesAsync(acceptAllChangesOnSuccess, cancellationToken).ConfigureAwait(false);
            if (own is not null)
            {
                await own.CommitAsync(cancellationToken).ConfigureAwait(false);
            }

            return saved;
        }
        finally
        {
            if (own is not null)
            {
                await own.DisposeAsync().ConfigureAwait(false);
            }
        }
    }

    public bool IsDeadlock(Exception exception) =>
        exception is SqlException { Number: 1205 } || exception?.InnerException is SqlException { Number: 1205 };

    private static ValueConverter<T, string> JsonConverter<T>() =>
        new(v => JsonSerializer.Serialize(v, JsonOptions), s => JsonSerializer.Deserialize<T>(s, JsonOptions)!);

    private static ValueComparer<T> JsonComparer<T>() =>
        new(
            (a, b) => JsonSerializer.Serialize(a, JsonOptions) == JsonSerializer.Serialize(b, JsonOptions),
            v => JsonSerializer.Serialize(v, JsonOptions).GetHashCode(StringComparison.Ordinal),
            v => JsonSerializer.Deserialize<T>(JsonSerializer.Serialize(v, JsonOptions), JsonOptions)!);
}

/// <summary>Maps a strongly typed id (record struct over Guid) to a uniqueidentifier. / Mapea un id tipado (record struct sobre Guid) a uniqueidentifier.</summary>
internal sealed class IdConverter<T>()
    : ValueConverter<T, Guid>(v => (Guid)typeof(T).GetProperty("Value")!.GetValue(v)!, g => (T)Activator.CreateInstance(typeof(T), g)!)
    where T : struct;
