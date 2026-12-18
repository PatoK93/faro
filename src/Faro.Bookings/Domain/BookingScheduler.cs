namespace Faro.Bookings.Domain;

/// <summary>
/// What the caller asks for. Attendees only limits meeting rooms (BR-12).
/// Lo que pide quien llama. Los asistentes solo limitan las salas de reunión (BR-12).
/// </summary>
public sealed record BookingRequest(SpaceId SpaceId, TimeInterval Interval, int Attendees = 1, string? PromoCode = null);

/// <summary>
/// Domain service that enforces the reservation rules BR-01 to BR-12 plus tenant isolation (BR-40, BR-42).
/// It is pure: callers load the relevant bookings and pass them in, so there is no I/O here.
/// Servicio de dominio que aplica las reglas de reserva BR-01 a BR-12 más el aislamiento por tenant (BR-40, BR-42).
/// Es puro: quien llama carga las reservas relevantes y las pasa, así que no hay E/S acá.
/// </summary>
public sealed class BookingScheduler(TimeProvider clock, PriceCalculator? pricing = null, RefundPolicy? refunds = null)
{
    private readonly PriceCalculator _pricing = pricing ?? new PriceCalculator();
    private readonly RefundPolicy _refunds = refunds ?? new RefundPolicy();

    public static readonly TimeSpan Slot = TimeSpan.FromMinutes(30);                        // BR-02
    public static readonly TimeSpan MaxDuration = TimeSpan.FromHours(8);                    // BR-03
    public static readonly TimeSpan HalfDay = TimeSpan.FromHours(4);                        // BR-03
    public static readonly TimeSpan MinLeadTime = TimeSpan.FromMinutes(15);                 // BR-05
    public static readonly TimeSpan MaxLeadTime = TimeSpan.FromDays(60);                    // BR-05

    /// <summary>
    /// UC-01: creates a Pending booking or throws a typed <see cref="DomainException"/>.
    /// UC-01: crea una reserva Pendiente o lanza una <see cref="DomainException"/> tipada.
    /// </summary>
    public Booking Create(
        Tenant tenant,
        Member member,
        BookingRequest request,
        IEnumerable<Booking> bookingsOfSpace,
        IEnumerable<Booking> bookingsOfMember)
    {
        ArgumentNullException.ThrowIfNull(tenant);
        ArgumentNullException.ThrowIfNull(member);
        ArgumentNullException.ThrowIfNull(request);
        ArgumentNullException.ThrowIfNull(bookingsOfSpace);
        ArgumentNullException.ThrowIfNull(bookingsOfMember);

        var now = clock.GetUtcNow();
        var space = tenant.GetSpace(request.SpaceId);

        EnsureSameTenant(tenant, member.TenantId);
        EnsureTenantActive(tenant);
        var location = tenant.GetLocation(space.LocationId);
        EnsureBookable(space, location);
        EnsureMemberNotBlocked(member, now);
        EnsureDuration(space, request.Interval);
        EnsureOpen(location, request.Interval);
        EnsureLeadTime(request.Interval, now);
        EnsureCapacity(space, request.Attendees);
        EnsureSpaceFree(tenant, space, request.Interval, bookingsOfSpace, now, ignore: null);
        var memberBookings = bookingsOfMember.ToList();
        EnsureMemberFree(member, request.Interval, memberBookings, now, ignore: null);

        var promo = ResolvePromo(tenant, request.PromoCode, now);
        var price = Price(tenant, member, space, location, request.Interval, promo, memberBookings, now);

        return Booking.CreatePending(tenant.Id, space.Id, member.Id, request.Interval, request.Attendees, now, price, promo?.Code);
    }

    /// <summary>
    /// BR-10: confirming needs a non-blocked member and a space that is still available.
    /// BR-10: confirmar exige un miembro no bloqueado y un espacio todavía disponible.
    /// </summary>
    public void Confirm(Tenant tenant, Member member, Booking booking, IEnumerable<Booking> bookingsOfSpace)
    {
        EnsureConfirmable(tenant, member, booking, bookingsOfSpace);
        var promo = booking.PromoCode is null ? null : tenant.FindPromoCode(booking.PromoCode);
        booking.Confirm(clock.GetUtcNow());
        promo?.Redeem();
    }

    /// <summary>
    /// The checks of BR-10 without changing anything: the saga runs them when payment is requested, so a booking that cannot be confirmed is refused before anyone is charged.
    /// Los chequeos de BR-10 sin cambiar nada: la saga los corre al pedir el pago, así una reserva que no puede confirmarse se rechaza antes de cobrar a nadie.
    /// </summary>
    public void EnsureConfirmable(Tenant tenant, Member member, Booking booking, IEnumerable<Booking> bookingsOfSpace)
    {
        ArgumentNullException.ThrowIfNull(tenant);
        ArgumentNullException.ThrowIfNull(member);
        ArgumentNullException.ThrowIfNull(booking);
        ArgumentNullException.ThrowIfNull(bookingsOfSpace);

        var now = clock.GetUtcNow();
        EnsureSameTenant(tenant, booking.TenantId);
        EnsureSameTenant(tenant, member.TenantId);
        EnsureTenantActive(tenant);

        var space = tenant.GetSpace(booking.SpaceId);
        EnsureBookable(space, tenant.GetLocation(space.LocationId));
        EnsureMemberNotBlocked(member, now);
        EnsureSpaceFree(tenant, space, booking.Interval, bookingsOfSpace, now, ignore: booking.Id);

        var promo = booking.PromoCode is null ? null : tenant.FindPromoCode(booking.PromoCode);
        if (promo is { HasUsesLeft: false })
        {
            throw new DomainException(DomainErrorCode.PromoCodeExhausted, "BR-24", $"The promo code {promo.Code} reached its usage cap.");
        }

        booking.EnsureCanConfirm(now);
    }

    /// <summary>
    /// UC-11: free start times of one space on a local date for a given duration, on a 30-minute grid,
    /// applying BR-01 to BR-07 (not the member rules). Sorted by start. An invalid duration throws.
    /// UC-11: horarios de inicio libres de un espacio en una fecha local para una duración dada, en grilla de 30 minutos,
    /// aplicando BR-01 a BR-07 (sin las reglas del miembro). Ordenados por inicio. Una duración inválida lanza error.
    /// </summary>
    public IReadOnlyList<TimeInterval> FreeSlots(
        Tenant tenant, SpaceId spaceId, DateOnly localDate, TimeSpan duration, IEnumerable<Booking> bookingsOfSpace)
    {
        ArgumentNullException.ThrowIfNull(tenant);
        ArgumentNullException.ThrowIfNull(bookingsOfSpace);

        var now = clock.GetUtcNow();
        var space = tenant.GetSpace(spaceId);
        var location = tenant.GetLocation(space.LocationId);
        EnsureTenantActive(tenant);
        EnsureBookable(space, location);
        EnsureDurationValue(space, duration);

        var others = bookingsOfSpace.ToList();
        var slots = new List<TimeInterval>();
        var first = localDate.ToDateTime(TimeOnly.MinValue);
        var last = first.AddDays(1);
        for (var local = first; local < last; local = local.AddMinutes(Slot.TotalMinutes))
        {
            // Skips local times that do not exist (clock change). / Saltea horas locales que no existen (cambio de horario).
            if (location.TimeZone.IsInvalidTime(local))
            {
                continue;
            }

            var start = new DateTimeOffset(local, location.TimeZone.GetUtcOffset(local));
            var interval = new TimeInterval(start, start + duration);
            if (location.IsOpenDuring(interval)
                && interval.Start >= now + MinLeadTime
                && interval.Start <= now + MaxLeadTime
                && IsSpaceFree(tenant, space, interval, others, now))
            {
                slots.Add(interval);
            }
        }

        return slots;
    }

    /// <summary>
    /// UC-211 (BR-07): the space went into maintenance, so every live booking that has not started yet is marked for relocation. Returns the ones marked.
    /// UC-211 (BR-07): el espacio entró en mantenimiento, así que toda reserva viva que aún no empezó se marca para reubicar. Retorna las marcadas.
    /// </summary>
    public IReadOnlyList<Booking> FlagForRelocation(IEnumerable<Booking> bookingsOfSpace)
    {
        ArgumentNullException.ThrowIfNull(bookingsOfSpace);
        var now = clock.GetUtcNow();
        return [.. bookingsOfSpace.Where(b => b.FlagForRelocation(now))];
    }

    /// <summary>
    /// UC-212 (BR-57): spaces where a booking marked for relocation could go: same type and location, active, big enough and free at its time
    /// (cleaning buffer included). Sorted by name. Changes nothing.
    /// UC-212 (BR-57): espacios a donde podría ir una reserva marcada para reubicar: mismo tipo y sede, activos, con capacidad y libres en su horario
    /// (con el buffer de limpieza). Ordenados por nombre. No cambia nada.
    /// </summary>
    public IReadOnlyList<Space> RelocationOptions(Tenant tenant, Booking booking, IEnumerable<Booking> bookingsOfCandidates)
    {
        ArgumentNullException.ThrowIfNull(tenant);
        ArgumentNullException.ThrowIfNull(booking);
        ArgumentNullException.ThrowIfNull(bookingsOfCandidates);
        EnsureSameTenant(tenant, booking.TenantId);
        EnsureNeedsRelocation(booking);

        var now = clock.GetUtcNow();
        var others = bookingsOfCandidates.ToList();
        return [.. tenant.Spaces
            .Where(sp => IsRelocationTarget(tenant, tenant.GetSpace(booking.SpaceId), sp, booking)
                && IsSpaceFree(tenant, sp, booking.Interval, others, now, booking.Id))
            .OrderBy(sp => sp.Name, StringComparer.Ordinal)];
    }

    /// <summary>
    /// UC-213 (BR-57): moves a booking marked for relocation to <paramref name="targetId"/>. Interval, price and payment stay as they were. Any broken rule throws.
    /// UC-213 (BR-57): mueve una reserva marcada para reubicar a <paramref name="targetId"/>. Horario, precio y pago quedan como estaban. Cualquier regla rota lanza error.
    /// </summary>
    public void Relocate(Tenant tenant, Booking booking, SpaceId targetId, IEnumerable<Booking> bookingsOfTarget)
    {
        ArgumentNullException.ThrowIfNull(tenant);
        ArgumentNullException.ThrowIfNull(booking);
        ArgumentNullException.ThrowIfNull(bookingsOfTarget);
        EnsureSameTenant(tenant, booking.TenantId);
        EnsureNeedsRelocation(booking);

        var target = tenant.GetSpace(targetId);
        EnsureBookable(target, tenant.GetLocation(target.LocationId));
        if (!IsRelocationTarget(tenant, tenant.GetSpace(booking.SpaceId), target, booking))
        {
            throw new DomainException(
                DomainErrorCode.InvalidRelocationTarget, "BR-57", "The target must be another space of the same type and location with room for the attendees.");
        }

        EnsureSpaceFree(tenant, target, booking.Interval, bookingsOfTarget, clock.GetUtcNow(), booking.Id);
        booking.RelocateTo(targetId);
    }

    private static void EnsureNeedsRelocation(Booking booking)
    {
        if (!booking.NeedsRelocation)
        {
            throw new DomainException(DomainErrorCode.InvalidStateTransition, "BR-57", "The booking is not marked for relocation.");
        }
    }

    private static bool IsRelocationTarget(Tenant tenant, Space from, Space candidate, Booking booking) =>
        candidate.Id != from.Id
        && candidate.Type == from.Type
        && candidate.LocationId == from.LocationId
        && candidate.Status == SpaceStatus.Active
        && tenant.GetLocation(candidate.LocationId).Status == LocationStatus.Active
        && (!candidate.IsMeetingRoom || booking.Attendees <= candidate.Capacity);

    /// <summary>
    /// UC-03: refund the member would get if the booking were cancelled now (BR-30, BR-32, BR-33, BR-34). Changes nothing.
    /// UC-03: reembolso que recibiría el miembro si la reserva se cancelara ahora (BR-30, BR-32, BR-33, BR-34). No cambia nada.
    /// </summary>
    public RefundDecision QuoteRefund(Tenant tenant, Member member, Booking booking, CancelInitiator initiator = CancelInitiator.Member)
    {
        ArgumentNullException.ThrowIfNull(tenant);
        ArgumentNullException.ThrowIfNull(member);
        ArgumentNullException.ThrowIfNull(booking);

        EnsureSameTenant(tenant, booking.TenantId);
        EnsureSameTenant(tenant, member.TenantId);
        if (booking.Status is not (BookingStatus.Pending or BookingStatus.Confirmed))
        {
            throw new DomainException(
                DomainErrorCode.InvalidStateTransition, "STATE", $"Cannot move a booking from {booking.Status} to {BookingStatus.Cancelled}.");
        }

        return Decide(tenant, member, booking, initiator);
    }

    /// <summary>
    /// Cancels the booking and stores the refund decided by the policy (BR-30 to BR-34).
    /// Cancela la reserva y guarda el reembolso decidido por la política (BR-30 a BR-34).
    /// </summary>
    public RefundDecision Cancel(Tenant tenant, Member member, Booking booking, string reason, CancelInitiator initiator = CancelInitiator.Member)
    {
        var refund = QuoteRefund(tenant, member, booking, initiator);
        booking.Cancel(clock.GetUtcNow(), reason, refund);
        return refund;
    }

    /// <summary>
    /// Marks No-show (BR-11): no refund (BR-30) and counts it on the member, who may get blocked (BR-31).
    /// Marca No-show (BR-11): sin reembolso (BR-30) y lo cuenta en el miembro, que puede quedar bloqueado (BR-31).
    /// </summary>
    public void MarkNoShow(Tenant tenant, Member member, Booking booking)
    {
        ArgumentNullException.ThrowIfNull(tenant);
        ArgumentNullException.ThrowIfNull(member);
        ArgumentNullException.ThrowIfNull(booking);

        EnsureSameTenant(tenant, booking.TenantId);
        EnsureSameTenant(tenant, member.TenantId);
        var now = clock.GetUtcNow();
        var refund = _refunds.Decide(new RefundContext(
            BookingStatus.NoShow, booking.Interval.Start - now, booking.Price.Total, CancelInitiator.Member, null, tenant.CancellationPolicy));
        booking.MarkNoShow(now, refund);
        member.RegisterNoShow(now);
    }

    private RefundDecision Decide(Tenant tenant, Member member, Booking booking, CancelInitiator initiator)
    {
        var plan = member.PlanId is { } planId ? tenant.GetPlan(planId) : null;
        return _refunds.Decide(new RefundContext(
            booking.Status,
            booking.Interval.Start - clock.GetUtcNow(),
            booking.Price.Total,
            initiator,
            plan?.FreeCancellationHours,
            tenant.CancellationPolicy));
    }

    // BR-24: unknown, outside its validity or out of uses means the booking is not priced with it.
    // BR-24: código desconocido, fuera de vigencia o sin usos disponibles: la reserva no se cotiza con él.
    private static PromoCode? ResolvePromo(Tenant tenant, string? code, DateTimeOffset now)
    {
        if (string.IsNullOrWhiteSpace(code))
        {
            return null;
        }

        var promo = tenant.FindPromoCode(code);
        if (promo is null || !promo.IsValidAt(now))
        {
            throw new DomainException(DomainErrorCode.PromoCodeInvalid, "BR-24", "The promo code does not exist or is not valid now.");
        }

        if (!promo.HasUsesLeft)
        {
            throw new DomainException(DomainErrorCode.PromoCodeExhausted, "BR-24", $"The promo code {promo.Code} reached its usage cap.");
        }

        return promo;
    }

    private PriceBreakdown Price(
        Tenant tenant, Member member, Space space, Location location, TimeInterval interval, PromoCode? promo, List<Booking> memberBookings, DateTimeOffset now)
    {
        var plan = member.PlanId is { } planId ? tenant.GetPlan(planId) : null;
        var remaining = plan is null ? 0m : Math.Max(0m, plan.IncludedRoomHours - IncludedHoursUsed(tenant, member, memberBookings, interval, location, now));
        return _pricing.Calculate(new PricingInput(
            tenant.Currency,
            space.HourlyRate,
            space.IsMeetingRoom,
            interval,
            location.TimeZone,
            tenant.VatRate,
            plan?.DiscountRate ?? 0m,
            promo?.DiscountRate ?? 0m,
            promo?.Code,
            remaining));
    }

    // BR-23: hours already covered this calendar month (local time of the location of the new booking).
    // Pending (not expired), Confirmed, CheckedIn, Completed and NoShow count; Cancelled and Expired give them back.
    // BR-23: horas ya cubiertas en el mes calendario (hora local de la sede de la nueva reserva).
    // Cuentan Pendiente (no vencida), Confirmada, Check-in, Completada y No-show; Cancelada y Vencida las devuelven.
    private static decimal IncludedHoursUsed(
        Tenant tenant, Member member, IEnumerable<Booking> bookings, TimeInterval interval, Location location, DateTimeOffset now)
    {
        var zone = location.TimeZone;
        var month = TimeZoneInfo.ConvertTime(interval.Start, zone);
        return bookings
            .Where(b => b.MemberId == member.Id
                && (b.IsActiveAt(now) || b.Status is BookingStatus.Completed or BookingStatus.NoShow)
                && TimeZoneInfo.ConvertTime(b.Interval.Start, zone) is var start
                && start.Year == month.Year
                && start.Month == month.Month)
            .Sum(b => b.Price.IncludedHoursCovered);
    }

    private static void EnsureSameTenant(Tenant tenant, TenantId other)
    {
        if (tenant.Id != other)
        {
            throw new DomainException(DomainErrorCode.CrossTenantOperation, "BR-40", "Operations cannot cross tenants.");
        }
    }

    private static void EnsureTenantActive(Tenant tenant)
    {
        if (tenant.Status == TenantStatus.Suspended)
        {
            throw new DomainException(DomainErrorCode.TenantSuspended, "BR-42", "The tenant is suspended and accepts no new bookings.");
        }
    }

    private static void EnsureBookable(Space space, Location location)
    {
        if (location.Status == LocationStatus.Inactive)
        {
            throw new DomainException(DomainErrorCode.LocationInactive, "UC-10", "The location was deactivated and takes no new bookings.");
        }

        if (space.Status == SpaceStatus.Inactive)
        {
            throw new DomainException(DomainErrorCode.SpaceInactive, "UC-10", "The space was deactivated and takes no new bookings.");
        }

        if (space.Status == SpaceStatus.UnderMaintenance)
        {
            throw new DomainException(DomainErrorCode.SpaceUnderMaintenance, "BR-07", "The space is under maintenance.");
        }
    }

    private static void EnsureMemberNotBlocked(Member member, DateTimeOffset now)
    {
        if (member.IsBlockedAt(now))
        {
            throw new DomainException(DomainErrorCode.MemberBlocked, "BR-10", "The member is blocked from booking.");
        }
    }

    private static void EnsureDuration(Space space, TimeInterval interval) => EnsureDurationValue(space, interval.Duration);

    private static void EnsureDurationValue(Space space, TimeSpan duration)
    {
        if (duration < Slot || duration.Ticks % Slot.Ticks != 0)
        {
            throw new DomainException(DomainErrorCode.InvalidDuration, "BR-02", "Duration must be at least 30 minutes and a multiple of 30.");
        }

        if (space.Type == SpaceType.FlexDesk)
        {
            if (duration != HalfDay && duration != MaxDuration)
            {
                throw new DomainException(DomainErrorCode.DurationExceedsMaximum, "BR-03", "Flex desks are booked for half a day (4 h) or a full day (8 h).");
            }

            return;
        }

        if (duration > MaxDuration)
        {
            throw new DomainException(DomainErrorCode.DurationExceedsMaximum, "BR-03", "The maximum duration is 8 hours.");
        }
    }

    private static void EnsureOpen(Location location, TimeInterval interval)
    {
        if (!location.IsOpenDuring(interval))
        {
            throw new DomainException(DomainErrorCode.OutsideOpeningHours, "BR-04", "The booking is outside the opening hours of the location.");
        }
    }

    private static void EnsureLeadTime(TimeInterval interval, DateTimeOffset now)
    {
        if (interval.Start < now + MinLeadTime)
        {
            throw new DomainException(DomainErrorCode.TooSoon, "BR-05", "Bookings need at least 15 minutes of notice.");
        }

        if (interval.Start > now + MaxLeadTime)
        {
            throw new DomainException(DomainErrorCode.TooFarInAdvance, "BR-05", "Bookings cannot be made more than 60 days ahead.");
        }
    }

    private static void EnsureCapacity(Space space, int attendees)
    {
        if (attendees < 1)
        {
            throw new DomainException(DomainErrorCode.InvalidAttendees, "BR-12", "A booking needs at least 1 attendee.");
        }

        if (space.IsMeetingRoom && attendees > space.Capacity)
        {
            throw new DomainException(DomainErrorCode.CapacityExceeded, "BR-12", $"The room holds at most {space.Capacity} attendees.");
        }
    }

    // BR-06: no overlap among active bookings; meeting rooms keep the cleaning buffer after each booking.
    // BR-06: sin solapamiento entre reservas activas; las salas de reunión mantienen el buffer de limpieza después de cada reserva.
    private static void EnsureSpaceFree(
        Tenant tenant, Space space, TimeInterval interval, IEnumerable<Booking> others, DateTimeOffset now, BookingId? ignore)
    {
        if (!IsSpaceFree(tenant, space, interval, others, now, ignore))
        {
            throw new DomainException(DomainErrorCode.SpaceNotAvailable, "BR-06", "The space is not available at that time.");
        }
    }

    private static bool IsSpaceFree(
        Tenant tenant, Space space, TimeInterval interval, IEnumerable<Booking> others, DateTimeOffset now, BookingId? ignore = null)
    {
        var buffer = space.IsMeetingRoom ? tenant.CleaningBuffer : TimeSpan.Zero;
        var wanted = interval.ExtendEnd(buffer);

        return !others.Any(b =>
            b.SpaceId == space.Id
            && b.Id != ignore
            && b.IsActiveAt(now)
            && b.Interval.ExtendEnd(buffer).Overlaps(wanted));
    }

    // BR-08: a member cannot hold two overlapping active bookings, even in different spaces.
    // BR-08: un miembro no puede tener dos reservas activas solapadas, aunque sean en espacios distintos.
    private static void EnsureMemberFree(
        Member member, TimeInterval interval, IEnumerable<Booking> others, DateTimeOffset now, BookingId? ignore)
    {
        var clash = others.Any(b =>
            b.MemberId == member.Id
            && b.Id != ignore
            && b.IsActiveAt(now)
            && b.Interval.Overlaps(interval));

        if (clash)
        {
            throw new DomainException(DomainErrorCode.MemberHasOverlappingBooking, "BR-08", "The member already has a booking at that time.");
        }
    }
}
