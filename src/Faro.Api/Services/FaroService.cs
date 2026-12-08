using Faro.Api.Contracts;
using Faro.Api.Infrastructure;
using Faro.Domain;

namespace Faro.Api.Services;

/// <summary>
/// Application service, one instance per request (scoped). It uses the singleton store and scheduler,
/// never the other way round: a singleton holding a scoped service is the classic lifetime bug.
/// Servicio de aplicación, una instancia por request (scoped). Usa el store y el scheduler singleton,
/// nunca al revés: un singleton que guarda un servicio scoped es el bug clásico de ciclos de vida.
/// </summary>
internal sealed partial class FaroService(FaroStore store, BookingScheduler scheduler, TimeProvider clock, ILogger<FaroService> logger)
{
    public Tenant CreateTenant(CreateTenantRequest r)
    {
        var tenant = new Tenant(TenantId.New(), r.Name, r.Currency, r.VatRate, r.CleaningBufferMinutes);
        lock (store.Gate)
        {
            store.Tenants[tenant.Id] = tenant;
        }

        return tenant;
    }

    public Tenant GetTenant(Guid id)
    {
        lock (store.Gate)
        {
            return Find(id);
        }
    }

    public Location AddLocation(Guid tenantId, CreateLocationRequest r)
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

        lock (store.Gate)
        {
            return Find(tenantId).AddLocation(r.Name, r.Address, zone, OpeningHours.Uniform(r.OpenDays, r.Open, r.Close));
        }
    }

    public Space AddSpace(Guid tenantId, CreateSpaceRequest r)
    {
        lock (store.Gate)
        {
            return Find(tenantId).AddSpace(new LocationId(r.LocationId), r.Name, r.Type, r.Capacity, r.HourlyRate, r.Attributes);
        }
    }

    public (IReadOnlyList<Space> Items, int Total) ListSpaces(Guid tenantId, int page, int pageSize)
    {
        lock (store.Gate)
        {
            var all = Find(tenantId).Spaces;
            return ([.. all.Skip((page - 1) * pageSize).Take(pageSize)], all.Count);
        }
    }

    public Member AddMember(Guid tenantId, CreateMemberRequest r)
    {
        lock (store.Gate)
        {
            var tenant = Find(tenantId);
            var member = new Member(MemberId.New(), tenant.Id, r.Name, r.Email);
            store.Members[member.Id] = member;
            return member;
        }
    }

    /// <summary>
    /// UC-01 with idempotency: the same key and payload returns the first answer; a different payload is rejected.
    /// UC-01 con idempotencia: misma clave y contenido devuelve la primera respuesta; otro contenido se rechaza.
    /// </summary>
    public (BookingResponse Booking, bool Replayed) CreateBooking(Guid tenantId, CreateBookingRequest r, string? idempotencyKey)
    {
        lock (store.Gate)
        {
            var tenant = Find(tenantId);
            if (idempotencyKey is not null && store.Idempotency.TryGetValue((tenant.Id, idempotencyKey), out var first))
            {
                if (first.Request != r)
                {
                    throw new IdempotencyKeyReuseException("This Idempotency-Key was already used with a different request.");
                }

                return (first.Response, true);
            }

            var member = FindMember(tenant, r.MemberId);
            var interval = new TimeInterval(r.Start, r.End);
            var booking = scheduler.Create(
                tenant,
                member,
                new BookingRequest(new SpaceId(r.SpaceId), interval, r.Attendees),
                store.Bookings.Where(b => b.TenantId == tenant.Id && b.SpaceId.Value == r.SpaceId),
                store.Bookings.Where(b => b.TenantId == tenant.Id && b.MemberId == member.Id));

            store.Bookings.Add(booking);
            var response = booking.ToResponse();
            if (idempotencyKey is not null)
            {
                store.Idempotency[(tenant.Id, idempotencyKey)] = (r, response);
            }

            LogCreated(logger, booking.Id.Value, tenant.Id.Value);
            return (response, false);
        }
    }

    public Booking GetBooking(Guid tenantId, Guid bookingId)
    {
        lock (store.Gate)
        {
            return FindBooking(Find(tenantId), bookingId);
        }
    }

    public (IReadOnlyList<Booking> Items, int Total) ListBookings(Guid tenantId, BookingStatus? status, int page, int pageSize)
    {
        lock (store.Gate)
        {
            var tenant = Find(tenantId);
            var all = store.Bookings
                .Where(b => b.TenantId == tenant.Id && (status is null || b.Status == status))
                .OrderBy(b => b.Interval.Start)
                .ToList();
            return ([.. all.Skip((page - 1) * pageSize).Take(pageSize)], all.Count);
        }
    }

    public Booking Confirm(Guid tenantId, Guid bookingId)
    {
        lock (store.Gate)
        {
            var tenant = Find(tenantId);
            var booking = FindBooking(tenant, bookingId);
            var member = store.Members[booking.MemberId];
            scheduler.Confirm(tenant, member, booking, store.Bookings.Where(b => b.SpaceId == booking.SpaceId));
            return booking;
        }
    }

    public Booking CheckIn(Guid tenantId, Guid bookingId)
    {
        lock (store.Gate)
        {
            var booking = FindBooking(Find(tenantId), bookingId);
            booking.CheckIn(clock.GetUtcNow());
            return booking;
        }
    }

    public Booking Cancel(Guid tenantId, Guid bookingId, string reason)
    {
        lock (store.Gate)
        {
            var booking = FindBooking(Find(tenantId), bookingId);
            booking.Cancel(clock.GetUtcNow(), reason);
            return booking;
        }
    }

    /// <summary>
    /// BR-09: expires every Pending booking past its deadline. Returns how many.
    /// BR-09: vence toda reserva Pendiente pasada de su plazo. Devuelve cuántas.
    /// </summary>
    public int ExpireOverdue()
    {
        var now = clock.GetUtcNow();
        lock (store.Gate)
        {
            var overdue = store.Bookings.Where(b => b.Status == BookingStatus.Pending && now >= b.ExpiresAt).ToList();
            foreach (var b in overdue)
            {
                b.Expire(now);
            }

            return overdue.Count;
        }
    }

    // Callers hold store.Gate. / Quien llama tiene store.Gate.
    private Tenant Find(Guid id) =>
        store.Tenants.GetValueOrDefault(new TenantId(id)) ?? throw NotFoundException.For("Tenant", id);

    private Member FindMember(Tenant tenant, Guid id) =>
        store.Members.GetValueOrDefault(new MemberId(id)) is { } m && m.TenantId == tenant.Id
            ? m
            : throw NotFoundException.For("Member", id);

    private Booking FindBooking(Tenant tenant, Guid id) =>
        store.Bookings.Find(b => b.TenantId == tenant.Id && b.Id.Value == id) ?? throw NotFoundException.For("Booking", id);

    [LoggerMessage(Level = LogLevel.Information, Message = "Booking {BookingId} created for tenant {TenantId}")]
    private static partial void LogCreated(ILogger logger, Guid bookingId, Guid tenantId);
}
