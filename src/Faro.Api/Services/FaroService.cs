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
internal sealed record SweepResult(int Expired, int NoShows);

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

    public (IReadOnlyList<Location> Items, int Total) ListLocations(Guid tenantId, bool includeInactive, int page, int pageSize)
    {
        lock (store.Gate)
        {
            var all = Find(tenantId).Locations.Where(l => includeInactive || l.Status == LocationStatus.Active).ToList();
            return ([.. all.Skip((page - 1) * pageSize).Take(pageSize)], all.Count);
        }
    }

    public Location GetLocation(Guid tenantId, Guid locationId)
    {
        lock (store.Gate)
        {
            return Find(tenantId).GetLocation(new LocationId(locationId));
        }
    }

    public Location UpdateLocation(Guid tenantId, Guid locationId, UpdateLocationRequest r)
    {
        if (r.Close <= r.Open)
        {
            throw new BadHttpRequestException("Close must be after Open.");
        }

        lock (store.Gate)
        {
            var location = Find(tenantId).GetLocation(new LocationId(locationId));
            location.Update(r.Name, r.Address, OpeningHours.Uniform(r.OpenDays, r.Open, r.Close));
            return location;
        }
    }

    public void DeactivateLocation(Guid tenantId, Guid locationId)
    {
        lock (store.Gate)
        {
            Find(tenantId).GetLocation(new LocationId(locationId)).Deactivate();
        }
    }

    public Space AddSpace(Guid tenantId, CreateSpaceRequest r)
    {
        lock (store.Gate)
        {
            return Find(tenantId).AddSpace(new LocationId(r.LocationId), r.Name, r.Type, r.Capacity, r.HourlyRate, r.Attributes);
        }
    }

    public (IReadOnlyList<Space> Items, int Total) ListSpaces(
        Guid tenantId, SpaceType? type, int? minCapacity, bool includeInactive, int page, int pageSize)
    {
        lock (store.Gate)
        {
            var all = Find(tenantId).Spaces
                .Where(sp => (type is null || sp.Type == type)
                    && (minCapacity is null || sp.Capacity >= minCapacity)
                    && (includeInactive || sp.Status != SpaceStatus.Inactive))
                .ToList();
            return ([.. all.Skip((page - 1) * pageSize).Take(pageSize)], all.Count);
        }
    }

    public Space GetSpace(Guid tenantId, Guid spaceId)
    {
        lock (store.Gate)
        {
            return Find(tenantId).GetSpace(new SpaceId(spaceId));
        }
    }

    public Space UpdateSpace(Guid tenantId, Guid spaceId, UpdateSpaceRequest r)
    {
        lock (store.Gate)
        {
            var space = Find(tenantId).GetSpace(new SpaceId(spaceId));
            space.Update(r.Name, r.Capacity, r.HourlyRate, r.Attributes);
            return space;
        }
    }

    public void DeactivateSpace(Guid tenantId, Guid spaceId)
    {
        lock (store.Gate)
        {
            Find(tenantId).GetSpace(new SpaceId(spaceId)).Deactivate();
        }
    }

    /// <summary>
    /// UC-11: free slots for one space, or for every active space of a type, on a local date.
    /// UC-11: franjas libres de un espacio, o de todos los espacios activos de un tipo, en una fecha local.
    /// </summary>
    public AvailabilityResponse Availability(Guid tenantId, Guid? spaceId, SpaceType? type, DateOnly date, int durationMinutes)
    {
        if ((spaceId is null) == (type is null))
        {
            throw new BadHttpRequestException("Give exactly one of spaceId or type.");
        }

        lock (store.Gate)
        {
            var tenant = Find(tenantId);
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
                var zone = tenant.GetLocation(space.LocationId).TimeZone;
                var booked = store.Bookings.Where(b => b.TenantId == tenant.Id && b.SpaceId == space.Id);
                var slots = scheduler.FreeSlots(tenant, space.Id, date, duration, booked)
                    .Select(i => new SlotResponse(TimeZoneInfo.ConvertTime(i.Start, zone), TimeZoneInfo.ConvertTime(i.End, zone)))
                    .ToList();
                result.Add(new SpaceAvailabilityResponse(space.Id.Value, space.Name, space.LocationId.Value, zone.Id, slots));
            }

            return new AvailabilityResponse(date, durationMinutes, result);
        }
    }

    public CancellationPolicy GetCancellationPolicy(Guid tenantId)
    {
        lock (store.Gate)
        {
            return Find(tenantId).CancellationPolicy;
        }
    }

    /// <summary>BR-30: the tenant sets its refund tiers. / BR-30: el tenant define sus tramos de reembolso.</summary>
    public CancellationPolicy SetCancellationPolicy(Guid tenantId, CancellationPolicyRequest r)
    {
        if (r.FullRefundBeyondHours <= r.PartialRefundFromHours)
        {
            throw new BadHttpRequestException("FullRefundBeyondHours must be greater than PartialRefundFromHours.");
        }

        var policy = new CancellationPolicy(
            TimeSpan.FromHours((double)r.FullRefundBeyondHours), TimeSpan.FromHours((double)r.PartialRefundFromHours), r.PartialRate);
        lock (store.Gate)
        {
            Find(tenantId).ChangeCancellationPolicy(policy);
            return policy;
        }
    }

    public Plan AddPlan(Guid tenantId, CreatePlanRequest r)
    {
        if (r.IncludedRoomHours % 0.5m != 0)
        {
            throw new BadHttpRequestException("IncludedRoomHours must be a multiple of 0.5.");
        }

        lock (store.Gate)
        {
            return Find(tenantId).AddPlan(r.Name, r.MonthlyPrice, r.IncludedRoomHours, r.DiscountRate, r.FreeCancellationHours);
        }
    }

    public IReadOnlyList<Plan> ListPlans(Guid tenantId)
    {
        lock (store.Gate)
        {
            return [.. Find(tenantId).Plans];
        }
    }

    public PromoCode AddPromoCode(Guid tenantId, CreatePromoCodeRequest r)
    {
        if (r.ValidUntil <= r.ValidFrom)
        {
            throw new BadHttpRequestException("ValidUntil must be after ValidFrom.");
        }

        lock (store.Gate)
        {
            var tenant = Find(tenantId);
            if (tenant.FindPromoCode(r.Code) is not null)
            {
                throw new ConflictException($"The promo code {r.Code.Trim().ToUpperInvariant()} already exists.");
            }

            return tenant.AddPromoCode(r.Code, r.DiscountRate, r.ValidFrom, r.ValidUntil, r.MaxUses);
        }
    }

    public Member AddMember(Guid tenantId, CreateMemberRequest r)
    {
        lock (store.Gate)
        {
            var tenant = Find(tenantId);
            PlanId? planId = r.PlanId is { } p ? tenant.GetPlan(new PlanId(p)).Id : null;
            var member = new Member(MemberId.New(), tenant.Id, r.Name, r.Email, planId: planId);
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
                new BookingRequest(new SpaceId(r.SpaceId), interval, r.Attendees, r.PromoCode),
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

    public (IReadOnlyList<Booking> Items, int Total) ListBookings(
        Guid tenantId, Guid? memberId, BookingStatus? status, DateTimeOffset? from, DateTimeOffset? to, int page, int pageSize)
    {
        if (from is { } f && to is { } t && t <= f)
        {
            throw new BadHttpRequestException("'to' must be after 'from'.");
        }

        lock (store.Gate)
        {
            var tenant = Find(tenantId);
            var all = store.Bookings
                .Where(b => b.TenantId == tenant.Id
                    && (memberId is null || b.MemberId.Value == memberId)
                    && (status is null || b.Status == status)
                    && (from is null || b.Interval.Start >= from)
                    && (to is null || b.Interval.Start < to))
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

    public Booking Cancel(Guid tenantId, Guid bookingId, CancelBookingRequest r)
    {
        var initiator = ToInitiator(r);
        lock (store.Gate)
        {
            var tenant = Find(tenantId);
            var booking = FindBooking(tenant, bookingId);
            scheduler.Cancel(tenant, store.Members[booking.MemberId], booking, r.Reason, initiator);
            return booking;
        }
    }

    /// <summary>UC-03: refund if the booking were cancelled now, without cancelling. / UC-03: reembolso si la reserva se cancelara ahora, sin cancelarla.</summary>
    public RefundDecision PreviewRefund(Guid tenantId, Guid bookingId, CancelBy initiator, OperatorReason? operatorReason)
    {
        var who = ToInitiator(initiator, operatorReason);
        lock (store.Gate)
        {
            var tenant = Find(tenantId);
            var booking = FindBooking(tenant, bookingId);
            return scheduler.QuoteRefund(tenant, store.Members[booking.MemberId], booking, who);
        }
    }

    /// <summary>BR-31: reception lifts a block with the reason on record. / BR-31: recepción levanta un bloqueo con el motivo registrado.</summary>
    public Member UnblockMember(Guid tenantId, Guid memberId, string reason)
    {
        lock (store.Gate)
        {
            var member = FindMember(Find(tenantId), memberId);
            member.Unblock(reason, clock.GetUtcNow());
            return member;
        }
    }

    private static CancelInitiator ToInitiator(CancelBookingRequest r) => ToInitiator(r.Initiator, r.OperatorReason);

    private static CancelInitiator ToInitiator(CancelBy initiator, OperatorReason? operatorReason) => (initiator, operatorReason) switch
    {
        (CancelBy.Member, _) => CancelInitiator.Member,
        (CancelBy.Operator, OperatorReason.Maintenance) => CancelInitiator.OperatorMaintenance,
        (CancelBy.Operator, OperatorReason.ForceMajeure) => CancelInitiator.OperatorForceMajeure,
        _ => throw new BadHttpRequestException("An operator cancellation needs operatorReason (Maintenance or ForceMajeure)."),
    };

    /// <summary>
    /// BR-09: expires every Pending booking past its deadline. BR-11: marks No-show every Confirmed booking
    /// whose check-in window closed, and counts it on the member. Returns how many of each.
    /// BR-09: vence toda reserva Pendiente pasada de su plazo. BR-11: marca No-show toda reserva Confirmada
    /// cuya ventana de check-in cerró, y lo suma al miembro. Devuelve cuántas de cada una.
    /// </summary>
    public SweepResult SweepOverdue()
    {
        var now = clock.GetUtcNow();
        lock (store.Gate)
        {
            var overdue = store.Bookings.Where(b => b.Status == BookingStatus.Pending && now >= b.ExpiresAt).ToList();
            foreach (var b in overdue)
            {
                b.Expire(now);
            }

            var missed = store.Bookings
                .Where(b => b.Status == BookingStatus.Confirmed && now > b.Interval.Start + Booking.CheckInClosesAfter)
                .ToList();
            foreach (var b in missed)
            {
                scheduler.MarkNoShow(store.Tenants[b.TenantId], store.Members[b.MemberId], b);
            }

            return new SweepResult(overdue.Count, missed.Count);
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
