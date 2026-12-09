using System.Data;
using System.Text.Json;
using Faro.Api.Contracts;
using Faro.Api.Data;
using Faro.Api.Infrastructure;
using Faro.Domain;
using Microsoft.Data.SqlClient;
using Microsoft.EntityFrameworkCore;

namespace Faro.Api.Services;

internal sealed record SweepResult(int Expired, int NoShows);

/// <summary>
/// Application service, one instance per request (scoped) over a scoped <see cref="FaroDbContext"/> (a unit of work).
/// Rules stay in Faro.Domain; this class loads, calls the domain, and saves. Booking creation and confirmation run
/// in a SERIALIZABLE transaction that first takes an update lock on the space row (ADR-002), so concurrent requests
/// for one space queue up and exactly one wins (UC-30).
/// Servicio de aplicación, una instancia por request (scoped) sobre un <see cref="FaroDbContext"/> scoped (unidad de
/// trabajo). Las reglas viven en Faro.Domain; esta clase carga, llama al dominio y guarda. Crear y confirmar una reserva
/// corren en una transacción SERIALIZABLE que primero toma un bloqueo de actualización sobre la fila del espacio
/// (ADR-002): los pedidos concurrentes al mismo espacio hacen cola y gana exactamente uno (UC-30).
/// </summary>
internal sealed partial class FaroService(
    FaroDbContext db, BookingScheduler scheduler, TimeProvider clock, IAvailabilityCache cache, ILogger<FaroService> logger)
{
    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web) { Converters = { new System.Text.Json.Serialization.JsonStringEnumConverter() } };

    private static readonly BookingStatus[] LiveStatuses = [BookingStatus.Pending, BookingStatus.Confirmed, BookingStatus.CheckedIn];

    public async Task<Tenant> CreateTenantAsync(CreateTenantRequest r, CancellationToken ct)
    {
        var tenant = new Tenant(TenantId.New(), r.Name, r.Currency, r.VatRate, r.CleaningBufferMinutes);
        db.UseTenant(tenant.Id.Value);
        db.Tenants.Add(tenant);
        await db.SaveChangesAsync(ct).ConfigureAwait(false);
        return tenant;
    }

    public async Task<Tenant> GetTenantAsync(Guid id, CancellationToken ct) => await FindTenantAsync(id, ct).ConfigureAwait(false);

    public async Task<Location> AddLocationAsync(Guid tenantId, CreateLocationRequest r, CancellationToken ct)
    {
        TimeZoneInfo zone;
        try
        {
            zone = TimeZoneInfo.FindSystemTimeZoneById(r.TimeZone);
        }
        catch (TimeZoneNotFoundException)
        {
            throw new BadHttpRequestException($"Unknown time zone '{r.TimeZone}'.");
        }

        if (r.Close <= r.Open)
        {
            throw new BadHttpRequestException("Close must be after Open.");
        }

        var tenant = await FindTenantAsync(tenantId, ct).ConfigureAwait(false);
        var location = tenant.AddLocation(r.Name, r.Address, zone, OpeningHours.Uniform(r.OpenDays, r.Open, r.Close));
        await db.SaveChangesAsync(ct).ConfigureAwait(false);
        return location;
    }

    public async Task<(IReadOnlyList<Location> Items, int Total)> ListLocationsAsync(
        Guid tenantId, bool includeInactive, int page, int pageSize, CancellationToken ct)
    {
        await EnsureTenantAsync(tenantId, ct).ConfigureAwait(false);
        var query = db.Locations.AsNoTracking().Where(l => includeInactive || l.Status == LocationStatus.Active);
        var total = await query.CountAsync(ct).ConfigureAwait(false);
        var items = await query.OrderBy(l => l.Name).ThenBy(l => l.Id).Skip((page - 1) * pageSize).Take(pageSize).ToListAsync(ct).ConfigureAwait(false);
        return (items, total);
    }

    public async Task<Location> GetLocationAsync(Guid tenantId, Guid locationId, CancellationToken ct)
    {
        await EnsureTenantAsync(tenantId, ct).ConfigureAwait(false);
        return await db.Locations.FirstOrDefaultAsync(l => l.Id == new LocationId(locationId), ct).ConfigureAwait(false)
            ?? throw NotFoundException.For("Location", locationId);
    }

    public async Task<Location> UpdateLocationAsync(Guid tenantId, Guid locationId, UpdateLocationRequest r, CancellationToken ct)
    {
        if (r.Close <= r.Open)
        {
            throw new BadHttpRequestException("Close must be after Open.");
        }

        var location = await GetLocationAsync(tenantId, locationId, ct).ConfigureAwait(false);
        location.Update(r.Name, r.Address, OpeningHours.Uniform(r.OpenDays, r.Open, r.Close));
        await db.SaveChangesAsync(ct).ConfigureAwait(false);
        return location;
    }

    public async Task DeactivateLocationAsync(Guid tenantId, Guid locationId, CancellationToken ct)
    {
        var location = await GetLocationAsync(tenantId, locationId, ct).ConfigureAwait(false);
        location.Deactivate();
        await db.SaveChangesAsync(ct).ConfigureAwait(false);
    }

    public async Task<Space> AddSpaceAsync(Guid tenantId, CreateSpaceRequest r, CancellationToken ct)
    {
        var tenant = await FindTenantAsync(tenantId, ct).ConfigureAwait(false);
        var space = tenant.AddSpace(new LocationId(r.LocationId), r.Name, r.Type, r.Capacity, r.HourlyRate, r.Attributes);
        await db.SaveChangesAsync(ct).ConfigureAwait(false);
        return space;
    }

    public async Task<(IReadOnlyList<Space> Items, int Total)> ListSpacesAsync(
        Guid tenantId, SpaceType? type, int? minCapacity, bool includeInactive, int page, int pageSize, CancellationToken ct)
    {
        await EnsureTenantAsync(tenantId, ct).ConfigureAwait(false);
        var query = db.Spaces.AsNoTracking().Where(sp => (type == null || sp.Type == type)
            && (minCapacity == null || sp.Capacity >= minCapacity)
            && (includeInactive || sp.Status != SpaceStatus.Inactive));
        var total = await query.CountAsync(ct).ConfigureAwait(false);
        var items = await query.OrderBy(sp => sp.Name).ThenBy(sp => sp.Id).Skip((page - 1) * pageSize).Take(pageSize).ToListAsync(ct).ConfigureAwait(false);
        return (items, total);
    }

    public async Task<Space> GetSpaceAsync(Guid tenantId, Guid spaceId, CancellationToken ct)
    {
        await EnsureTenantAsync(tenantId, ct).ConfigureAwait(false);
        return await db.Spaces.FirstOrDefaultAsync(s => s.Id == new SpaceId(spaceId), ct).ConfigureAwait(false)
            ?? throw new DomainException(DomainErrorCode.SpaceNotFound, "BR-40", $"Space {spaceId} does not exist in this tenant.");
    }

    public async Task<Space> UpdateSpaceAsync(Guid tenantId, Guid spaceId, UpdateSpaceRequest r, CancellationToken ct)
    {
        var space = await GetSpaceAsync(tenantId, spaceId, ct).ConfigureAwait(false);
        space.Update(r.Name, r.Capacity, r.HourlyRate, r.Attributes);
        await db.SaveChangesAsync(ct).ConfigureAwait(false);
        await cache.InvalidateSpaceAsync(tenantId, spaceId, ct).ConfigureAwait(false);
        return space;
    }

    public async Task DeactivateSpaceAsync(Guid tenantId, Guid spaceId, CancellationToken ct)
    {
        var space = await GetSpaceAsync(tenantId, spaceId, ct).ConfigureAwait(false);
        space.Deactivate();
        await db.SaveChangesAsync(ct).ConfigureAwait(false);
        await cache.InvalidateSpaceAsync(tenantId, spaceId, ct).ConfigureAwait(false);
    }

    public async Task<AvailabilityResponse> AvailabilityAsync(
        Guid tenantId, Guid? spaceId, SpaceType? type, DateOnly date, int durationMinutes, CancellationToken ct)
    {
        if ((spaceId is null) == (type is null))
        {
            throw new BadHttpRequestException("Give exactly one of spaceId or type.");
        }

        var tenant = await FindTenantAsync(tenantId, ct).ConfigureAwait(false);
        var spaces = spaceId is { } id
            ? [tenant.GetSpace(new SpaceId(id))]
            : tenant.Spaces
                .Where(sp => sp.Type == type
                    && sp.Status == SpaceStatus.Active
                    && tenant.GetLocation(sp.LocationId).Status == LocationStatus.Active)
                .ToList();

        var duration = TimeSpan.FromMinutes(durationMinutes);
        var result = new List<SpaceAvailabilityResponse>();
        foreach (var space in spaces)
        {
            if (await cache.GetAsync(tenantId, space.Id.Value, date, durationMinutes, ct).ConfigureAwait(false) is { } hit)
            {
                result.Add(hit);
                continue;
            }

            var zone = tenant.GetLocation(space.LocationId).TimeZone;
            var window = new DateTimeOffset(date.ToDateTime(TimeOnly.MinValue), TimeSpan.Zero);
            var booked = await LiveBookingsOfSpaceAsync(space.Id, window.AddDays(-1), window.AddDays(2), ct).ConfigureAwait(false);
            var slots = scheduler.FreeSlots(tenant, space.Id, date, duration, booked)
                .Select(i => new SlotResponse(TimeZoneInfo.ConvertTime(i.Start, zone), TimeZoneInfo.ConvertTime(i.End, zone)))
                .ToList();
            var fresh = new SpaceAvailabilityResponse(space.Id.Value, space.Name, space.LocationId.Value, zone.Id, slots);
            await cache.SetAsync(tenantId, space.Id.Value, date, durationMinutes, fresh, ct).ConfigureAwait(false);
            result.Add(fresh);
        }

        return new AvailabilityResponse(date, durationMinutes, result);
    }

    public async Task<CancellationPolicy> GetCancellationPolicyAsync(Guid tenantId, CancellationToken ct) =>
        (await FindTenantAsync(tenantId, ct).ConfigureAwait(false)).CancellationPolicy;

    public async Task<CancellationPolicy> SetCancellationPolicyAsync(Guid tenantId, CancellationPolicyRequest r, CancellationToken ct)
    {
        if (r.FullRefundBeyondHours <= r.PartialRefundFromHours)
        {
            throw new BadHttpRequestException("FullRefundBeyondHours must be greater than PartialRefundFromHours.");
        }

        var policy = new CancellationPolicy(
            TimeSpan.FromHours((double)r.FullRefundBeyondHours), TimeSpan.FromHours((double)r.PartialRefundFromHours), r.PartialRate);
        var tenant = await FindTenantAsync(tenantId, ct).ConfigureAwait(false);
        tenant.ChangeCancellationPolicy(policy);
        await db.SaveChangesAsync(ct).ConfigureAwait(false);
        return policy;
    }

    public async Task<Plan> AddPlanAsync(Guid tenantId, CreatePlanRequest r, CancellationToken ct)
    {
        if (r.IncludedRoomHours % 0.5m != 0)
        {
            throw new BadHttpRequestException("IncludedRoomHours must be a multiple of 0.5.");
        }

        var tenant = await FindTenantAsync(tenantId, ct).ConfigureAwait(false);
        var plan = tenant.AddPlan(r.Name, r.MonthlyPrice, r.IncludedRoomHours, r.DiscountRate, r.FreeCancellationHours);
        await db.SaveChangesAsync(ct).ConfigureAwait(false);
        return plan;
    }

    public async Task<IReadOnlyList<Plan>> ListPlansAsync(Guid tenantId, CancellationToken ct) =>
        [.. (await FindTenantAsync(tenantId, ct).ConfigureAwait(false)).Plans];

    public async Task<PromoCode> AddPromoCodeAsync(Guid tenantId, CreatePromoCodeRequest r, CancellationToken ct)
    {
        if (r.ValidUntil <= r.ValidFrom)
        {
            throw new BadHttpRequestException("ValidUntil must be after ValidFrom.");
        }

        var tenant = await FindTenantAsync(tenantId, ct).ConfigureAwait(false);
        if (tenant.FindPromoCode(r.Code) is not null)
        {
            throw new ConflictException($"The promo code {r.Code.Trim().ToUpperInvariant()} already exists.");
        }

        var promo = tenant.AddPromoCode(r.Code, r.DiscountRate, r.ValidFrom, r.ValidUntil, r.MaxUses);
        await db.SaveChangesAsync(ct).ConfigureAwait(false);
        return promo;
    }

    public async Task<Member> AddMemberAsync(Guid tenantId, CreateMemberRequest r, CancellationToken ct)
    {
        var tenant = await FindTenantAsync(tenantId, ct).ConfigureAwait(false);
        PlanId? planId = r.PlanId is { } p ? tenant.GetPlan(new PlanId(p)).Id : null;
        var member = new Member(MemberId.New(), tenant.Id, r.Name, r.Email, planId: planId);
        db.Members.Add(member);
        await db.SaveChangesAsync(ct).ConfigureAwait(false);
        return member;
    }

    public async Task<(BookingResponse Booking, bool Replayed)> CreateBookingAsync(
        Guid tenantId, CreateBookingRequest r, string? idempotencyKey, CancellationToken ct) =>
        await RetryOnDeadlockAsync(async () =>
        {
            var tenant = await FindTenantAsync(tenantId, ct).ConfigureAwait(false);
            if (await ReplayAsync(r, idempotencyKey, ct).ConfigureAwait(false) is { } replay)
            {
                return (replay, true);
            }

            var member = await FindMemberAsync(r.MemberId, ct).ConfigureAwait(false);
            var interval = new TimeInterval(r.Start, r.End);
            var spaceId = new SpaceId(r.SpaceId);

            using var tx = await db.Database.BeginTransactionAsync(IsolationLevel.Serializable, ct).ConfigureAwait(false);
            await LockAsync(spaceId, member.Id, ct).ConfigureAwait(false);

            // Re-check inside the lock: a concurrent request with the same key may have committed while we waited.
            // Volver a chequear dentro del bloqueo: un pedido concurrente con la misma clave pudo confirmar mientras esperábamos.
            if (await ReplayAsync(r, idempotencyKey, ct).ConfigureAwait(false) is { } late)
            {
                return (late, true);
            }

            var ofSpace = await LiveBookingsOfSpaceAsync(spaceId, interval.Start.AddDays(-1), interval.End.AddDays(1), ct).ConfigureAwait(false);
            var ofMember = await db.Bookings.AsNoTracking()
                .Where(b => b.MemberId == member.Id && b.Interval.Start > interval.Start.AddDays(-35) && b.Interval.Start < interval.Start.AddDays(35))
                .ToListAsync(ct).ConfigureAwait(false);

            var booking = scheduler.Create(tenant, member, new BookingRequest(spaceId, interval, r.Attendees, r.PromoCode), ofSpace, ofMember);
            db.Bookings.Add(booking);
            var response = booking.ToResponse();
            if (idempotencyKey is not null)
            {
                db.IdempotencyRecords.Add(new IdempotencyRecord
                {
                    TenantId = tenant.Id,
                    Key = idempotencyKey,
                    RequestJson = JsonSerializer.Serialize(r, Json),
                    ResponseJson = JsonSerializer.Serialize(response, Json),
                });
            }

            await db.SaveChangesAsync(ct).ConfigureAwait(false);
            await tx.CommitAsync(ct).ConfigureAwait(false);
            await cache.InvalidateSpaceAsync(tenantId, r.SpaceId, ct).ConfigureAwait(false);
            LogCreated(logger, booking.Id.Value, tenant.Id.Value);
            return (response, false);
        }).ConfigureAwait(false);

    public async Task<Booking> GetBookingAsync(Guid tenantId, Guid bookingId, CancellationToken ct)
    {
        await EnsureTenantAsync(tenantId, ct).ConfigureAwait(false);
        return await FindBookingAsync(bookingId, ct).ConfigureAwait(false);
    }

    public async Task<(IReadOnlyList<Booking> Items, int Total)> ListBookingsAsync(
        Guid tenantId, Guid? memberId, BookingStatus? status, DateTimeOffset? from, DateTimeOffset? to, int page, int pageSize, CancellationToken ct)
    {
        if (from is { } f && to is { } t && t <= f)
        {
            throw new BadHttpRequestException("'to' must be after 'from'.");
        }

        await EnsureTenantAsync(tenantId, ct).ConfigureAwait(false);
        var query = db.Bookings.AsNoTracking().Where(b =>
            (memberId == null || b.MemberId == new MemberId(memberId.Value))
            && (status == null || b.Status == status)
            && (from == null || b.Interval.Start >= from)
            && (to == null || b.Interval.Start < to));
        var total = await query.CountAsync(ct).ConfigureAwait(false);
        var items = await query.OrderBy(b => b.Interval.Start).ThenBy(b => b.Id).Skip((page - 1) * pageSize).Take(pageSize).ToListAsync(ct).ConfigureAwait(false);
        return (items, total);
    }

    public async Task<Booking> ConfirmAsync(Guid tenantId, Guid bookingId, CancellationToken ct) =>
        await RetryOnDeadlockAsync(async () =>
        {
            var tenant = await FindTenantAsync(tenantId, ct).ConfigureAwait(false);
            var booking = await FindBookingAsync(bookingId, ct).ConfigureAwait(false);
            var member = await FindMemberAsync(booking.MemberId.Value, ct).ConfigureAwait(false);

            using var tx = await db.Database.BeginTransactionAsync(IsolationLevel.Serializable, ct).ConfigureAwait(false);
            await LockAsync(booking.SpaceId, member.Id, ct).ConfigureAwait(false);
            var ofSpace = await LiveBookingsOfSpaceAsync(booking.SpaceId, booking.Interval.Start.AddDays(-1), booking.Interval.End.AddDays(1), ct).ConfigureAwait(false);
            scheduler.Confirm(tenant, member, booking, ofSpace);
            await db.SaveChangesAsync(ct).ConfigureAwait(false);
            await tx.CommitAsync(ct).ConfigureAwait(false);
            await cache.InvalidateSpaceAsync(tenantId, booking.SpaceId.Value, ct).ConfigureAwait(false);
            return booking;
        }).ConfigureAwait(false);

    public async Task<Booking> CheckInAsync(Guid tenantId, Guid bookingId, CancellationToken ct)
    {
        await EnsureTenantAsync(tenantId, ct).ConfigureAwait(false);
        var booking = await FindBookingAsync(bookingId, ct).ConfigureAwait(false);
        booking.CheckIn(clock.GetUtcNow());
        await db.SaveChangesAsync(ct).ConfigureAwait(false);
        return booking;
    }

    public async Task<Booking> CancelAsync(Guid tenantId, Guid bookingId, CancelBookingRequest r, CancellationToken ct)
    {
        var initiator = ToInitiator(r);
        var tenant = await FindTenantAsync(tenantId, ct).ConfigureAwait(false);
        var booking = await FindBookingAsync(bookingId, ct).ConfigureAwait(false);
        var member = await FindMemberAsync(booking.MemberId.Value, ct).ConfigureAwait(false);
        scheduler.Cancel(tenant, member, booking, r.Reason, initiator);
        await db.SaveChangesAsync(ct).ConfigureAwait(false);
        await cache.InvalidateSpaceAsync(tenantId, booking.SpaceId.Value, ct).ConfigureAwait(false);
        return booking;
    }

    public async Task<RefundDecision> PreviewRefundAsync(Guid tenantId, Guid bookingId, CancelBy initiator, OperatorReason? operatorReason, CancellationToken ct)
    {
        var who = ToInitiator(initiator, operatorReason);
        var tenant = await FindTenantAsync(tenantId, ct).ConfigureAwait(false);
        var booking = await FindBookingAsync(bookingId, ct).ConfigureAwait(false);
        var member = await FindMemberAsync(booking.MemberId.Value, ct).ConfigureAwait(false);
        return scheduler.QuoteRefund(tenant, member, booking, who);
    }

    public async Task<Member> UnblockMemberAsync(Guid tenantId, Guid memberId, string reason, CancellationToken ct)
    {
        await EnsureTenantAsync(tenantId, ct).ConfigureAwait(false);
        var member = await FindMemberAsync(memberId, ct).ConfigureAwait(false);
        member.Unblock(reason, clock.GetUtcNow());
        await db.SaveChangesAsync(ct).ConfigureAwait(false);
        return member;
    }

    /// <summary>
    /// Expires overdue Pending bookings (BR-09) and marks missed ones No-show (BR-11), across ALL tenants: it is the one
    /// place that opts out of the tenant filter on purpose.
    /// Vence las Pendientes vencidas (BR-09) y marca No-show las perdidas (BR-11), en TODOS los tenants: es el único
    /// lugar que se salta el filtro de tenant a propósito.
    /// </summary>
    public async Task<SweepResult> SweepOverdueAsync(CancellationToken ct)
    {
        var now = clock.GetUtcNow();
        var overdue = await db.Bookings.IgnoreQueryFilters().Where(b => b.Status == BookingStatus.Pending && b.ExpiresAt <= now).ToListAsync(ct).ConfigureAwait(false);
        foreach (var b in overdue)
        {
            b.Expire(now);
        }

        var missed = await db.Bookings.IgnoreQueryFilters()
            .Where(b => b.Status == BookingStatus.Confirmed && b.Interval.Start < now.AddMinutes(-30))
            .ToListAsync(ct).ConfigureAwait(false);
        foreach (var b in missed)
        {
            var tenant = await db.Tenants.IgnoreQueryFilters().FirstAsync(t => t.Id == b.TenantId, ct).ConfigureAwait(false);
            var member = await db.Members.IgnoreQueryFilters().FirstAsync(m => m.Id == b.MemberId, ct).ConfigureAwait(false);
            scheduler.MarkNoShow(tenant, member, b);
        }

        if (overdue.Count > 0 || missed.Count > 0)
        {
            await db.SaveChangesAsync(ct).ConfigureAwait(false);
            foreach (var b in overdue.Concat(missed).DistinctBy(x => (x.TenantId, x.SpaceId)))
            {
                await cache.InvalidateSpaceAsync(b.TenantId.Value, b.SpaceId.Value, ct).ConfigureAwait(false);
            }
        }

        return new SweepResult(overdue.Count, missed.Count);
    }

    private static CancelInitiator ToInitiator(CancelBookingRequest r) => ToInitiator(r.Initiator, r.OperatorReason);

    private static CancelInitiator ToInitiator(CancelBy initiator, OperatorReason? operatorReason) => (initiator, operatorReason) switch
    {
        (CancelBy.Member, _) => CancelInitiator.Member,
        (CancelBy.Operator, OperatorReason.Maintenance) => CancelInitiator.OperatorMaintenance,
        (CancelBy.Operator, OperatorReason.ForceMajeure) => CancelInitiator.OperatorForceMajeure,
        _ => throw new BadHttpRequestException("An operator cancellation needs operatorReason (Maintenance or ForceMajeure)."),
    };

    private static bool IsDeadlock(Exception ex) => ex is SqlException { Number: 1205 } || ex.InnerException is SqlException { Number: 1205 };

    /// <summary>
    /// A deadlock victim (SQL error 1205) is safe to retry: its transaction was rolled back whole. Locks are always taken in
    /// the same order (space, then member), which is what keeps this loop from ever spinning (docs/queries.md, section 7).
    /// A la víctima de un deadlock (error 1205) se la puede reintentar: su transacción se revirtió entera. Los bloqueos se
    /// toman siempre en el mismo orden (espacio y luego miembro), lo que evita que este ciclo gire (docs/queries.md, sección 7).
    /// </summary>
    private async Task<T> RetryOnDeadlockAsync<T>(Func<Task<T>> work)
    {
        for (var attempt = 1; ; attempt++)
        {
            try
            {
                return await work().ConfigureAwait(false);
            }
            catch (Exception ex) when (IsDeadlock(ex) && attempt < 3)
            {
                db.ChangeTracker.Clear();
                LogDeadlock(logger, attempt);
            }
        }
    }

    // Update locks held until the transaction ends. Always space first, then member: a fixed order cannot deadlock.
    // Bloqueos de actualización retenidos hasta que termina la transacción. Siempre espacio y luego miembro: un orden fijo no genera deadlock.
    private async Task LockAsync(SpaceId spaceId, MemberId memberId, CancellationToken ct)
    {
        var tenant = db.CurrentTenant.Value;
        var space = await db.Database
            .SqlQuery<int>($"SELECT 1 AS [Value] FROM Spaces WITH (UPDLOCK, HOLDLOCK) WHERE Id = {spaceId.Value} AND TenantId = {tenant}")
            .ToListAsync(ct).ConfigureAwait(false);
        if (space.Count == 0)
        {
            throw new DomainException(DomainErrorCode.SpaceNotFound, "BR-40", $"Space {spaceId} does not exist in this tenant.");
        }

        await db.Database
            .SqlQuery<int>($"SELECT 1 AS [Value] FROM Members WITH (UPDLOCK, HOLDLOCK) WHERE Id = {memberId.Value} AND TenantId = {tenant}")
            .ToListAsync(ct).ConfigureAwait(false);
    }

    private async Task<BookingResponse?> ReplayAsync(CreateBookingRequest r, string? key, CancellationToken ct)
    {
        if (key is null)
        {
            return null;
        }

        var first = await db.IdempotencyRecords.AsNoTracking().FirstOrDefaultAsync(x => x.Key == key, ct).ConfigureAwait(false);
        if (first is null)
        {
            return null;
        }

        if (JsonSerializer.Deserialize<CreateBookingRequest>(first.RequestJson, Json) != r)
        {
            throw new IdempotencyKeyReuseException("This Idempotency-Key was already used with a different request.");
        }

        return JsonSerializer.Deserialize<BookingResponse>(first.ResponseJson, Json)!;
    }

    private async Task<List<Booking>> LiveBookingsOfSpaceAsync(SpaceId spaceId, DateTimeOffset from, DateTimeOffset to, CancellationToken ct) =>
        await db.Bookings.AsNoTracking()
            .Where(b => b.SpaceId == spaceId && LiveStatuses.Contains(b.Status) && b.Interval.End > from && b.Interval.Start < to)
            .ToListAsync(ct).ConfigureAwait(false);

    private async Task EnsureTenantAsync(Guid id, CancellationToken ct)
    {
        db.UseTenant(id);
        if (!await db.Tenants.AnyAsync(t => t.Id == new TenantId(id), ct).ConfigureAwait(false))
        {
            throw NotFoundException.For("Tenant", id);
        }
    }

    // The whole tenant aggregate (catalog) in 5 queries instead of a cartesian product. / El agregado tenant completo (catálogo) en 5 consultas en vez de un producto cartesiano.
    private async Task<Tenant> FindTenantAsync(Guid id, CancellationToken ct)
    {
        db.UseTenant(id);
        return await db.Tenants
            .Include(t => t.Locations)
            .Include(t => t.Spaces)
            .Include(t => t.Plans)
            .Include(t => t.PromoCodes)
            .AsSplitQuery()
            .FirstOrDefaultAsync(t => t.Id == new TenantId(id), ct).ConfigureAwait(false)
            ?? throw NotFoundException.For("Tenant", id);
    }

    private async Task<Member> FindMemberAsync(Guid id, CancellationToken ct) =>
        await db.Members.FirstOrDefaultAsync(m => m.Id == new MemberId(id), ct).ConfigureAwait(false)
            ?? throw NotFoundException.For("Member", id);

    private async Task<Booking> FindBookingAsync(Guid id, CancellationToken ct) =>
        await db.Bookings.FirstOrDefaultAsync(b => b.Id == new BookingId(id), ct).ConfigureAwait(false)
            ?? throw NotFoundException.For("Booking", id);

    [LoggerMessage(Level = LogLevel.Information, Message = "Booking {BookingId} created for tenant {TenantId}")]
    private static partial void LogCreated(ILogger logger, Guid bookingId, Guid tenantId);

    [LoggerMessage(Level = LogLevel.Warning, Message = "Deadlock victim on attempt {Attempt}; retrying the whole transaction")]
    private static partial void LogDeadlock(ILogger logger, int attempt);
}
