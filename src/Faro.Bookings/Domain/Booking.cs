namespace Faro.Bookings.Domain;

public readonly record struct StatusChange(BookingStatus Status, DateTimeOffset At);

/// <summary>
/// Reservation of a space by a member. Aggregate root; references Space and Member by id only.
/// Lifecycle: Pending → Confirmed → CheckedIn → Completed. From Pending: Expired or Cancelled.
/// From Confirmed: Cancelled or NoShow. Final states never go back.
/// Reserva de un espacio por un miembro. Raíz de agregado; referencia a Space y Member solo por id.
/// Ciclo de vida: Pendiente → Confirmada → Check-in → Completada. Desde Pendiente: Vencida o Cancelada.
/// Desde Confirmada: Cancelada o No-show. Los estados finales nunca vuelven atrás.
/// </summary>
public sealed class Booking
{
    public static readonly TimeSpan PendingLifetime = TimeSpan.FromMinutes(15);          // BR-09
    public static readonly TimeSpan CheckInOpensBefore = TimeSpan.FromMinutes(15);       // BR-11
    public static readonly TimeSpan CheckInClosesAfter = TimeSpan.FromMinutes(30);       // BR-11

    private readonly List<StatusChange> _history = [];
    private readonly List<IDomainEvent> _domainEvents = [];

    /// <summary>Events raised by this aggregate and not yet dispatched (ADR-035). / Eventos levantados por este agregado y aún no despachados (ADR-035).</summary>
    public IReadOnlyList<IDomainEvent> DomainEvents => _domainEvents;

    /// <summary>Called by the application layer once the events were dispatched. / Lo llama la capa de aplicación cuando los eventos ya se despacharon.</summary>
    public void ClearDomainEvents() => _domainEvents.Clear();

    // Parameterless constructor for the persistence layer (EF Core materializes through it). / Constructor sin parámetros para la capa de persistencia (EF Core materializa por él).
    private Booking() => Price = null!;

    private Booking(
        BookingId id, TenantId tenantId, SpaceId spaceId, MemberId memberId, TimeInterval interval, int attendees, DateTimeOffset now, PriceBreakdown price, string? promoCode)
    {
        Id = id;
        TenantId = tenantId;
        SpaceId = spaceId;
        MemberId = memberId;
        Interval = interval;
        Attendees = attendees;
        Price = price;
        PromoCode = promoCode;
        CreatedAt = now.ToUniversalTime();
        ExpiresAt = CreatedAt + PendingLifetime;
        Status = BookingStatus.Pending;
        _history.Add(new StatusChange(Status, CreatedAt));
    }

    public BookingId Id { get; }

    public TenantId TenantId { get; }

    /// <summary>Space of the booking; changes only by a relocation (BR-57). / Espacio de la reserva; cambia solo por una reubicación (BR-57).</summary>
    public SpaceId SpaceId { get; private set; }

    public MemberId MemberId { get; }

    public TimeInterval Interval { get; }

    public int Attendees { get; }

    /// <summary>Price calculated at creation with the breakdown of every step (UC-01, BR-25). / Precio calculado al crear, con el desglose de cada paso (UC-01, BR-25).</summary>
    public PriceBreakdown Price { get; }

    /// <summary>Promo code applied to the price, counted as used when the booking is confirmed (BR-24). / Código promocional aplicado al precio; cuenta como usado al confirmar la reserva (BR-24).</summary>
    public string? PromoCode { get; }

    public BookingStatus Status { get; private set; }

    /// <summary>The space went into maintenance and this live booking must move to another space or be cancelled (BR-07, BR-57). / El espacio entró en mantenimiento y esta reserva viva debe moverse a otro espacio o cancelarse (BR-07, BR-57).</summary>
    public bool NeedsRelocation { get; private set; }

    public DateTimeOffset CreatedAt { get; }

    /// <summary>
    /// Instant after which a Pending booking no longer holds the space (BR-09).
    /// Instante a partir del cual una reserva Pendiente deja de retener el espacio (BR-09).
    /// </summary>
    public DateTimeOffset ExpiresAt { get; }

    public string? CancellationReason { get; private set; }

    /// <summary>State of the payment saga (UC-60 to UC-62). / Estado de la saga de pago (UC-60 a UC-62).</summary>
    public PaymentStatus PaymentStatus { get; private set; }

    /// <summary>Idempotency key of the charge, fixed when the payment is requested (BR-54). / Clave de idempotencia del cobro, fijada al pedir el pago (BR-54).</summary>
    public Guid? PaymentKey { get; private set; }

    /// <summary>Number of the invoice, known once the payment is approved (BR-51). / Número de la factura, conocido cuando se aprueba el pago (BR-51).</summary>
    public string? InvoiceNumber { get; private set; }

    /// <summary>Refund decided when the booking was cancelled or marked No-show; null before that (BR-30 to BR-34). / Reembolso decidido al cancelar o marcar No-show; null antes de eso (BR-30 a BR-34).</summary>
    public RefundDecision? Refund { get; private set; }

    public IReadOnlyList<StatusChange> History => _history;

    /// <summary>
    /// Active = occupies the space: Pending and not expired, Confirmed or CheckedIn (BR-06).
    /// Activa = ocupa el espacio: Pendiente no vencida, Confirmada o con Check-in (BR-06).
    /// </summary>
    public bool IsActiveAt(DateTimeOffset now) => Status switch
    {
        BookingStatus.Pending => now < ExpiresAt,
        BookingStatus.Confirmed or BookingStatus.CheckedIn => true,
        _ => false,
    };

    internal static Booking CreatePending(
        TenantId tenantId,
        SpaceId spaceId,
        MemberId memberId,
        TimeInterval interval,
        int attendees,
        DateTimeOffset now,
        PriceBreakdown price,
        string? promoCode) =>
        new(BookingId.New(), tenantId, spaceId, memberId, interval, attendees, now, price, promoCode);

    /// <summary>Throws if the booking cannot be confirmed now: not Pending or already expired (BR-09). / Lanza error si la reserva no puede confirmarse ahora: no está Pendiente o ya venció (BR-09).</summary>
    public void EnsureCanConfirm(DateTimeOffset now)
    {
        Require(Status == BookingStatus.Pending, BookingStatus.Confirmed);
        if (now >= ExpiresAt)
        {
            throw new DomainException(DomainErrorCode.BookingExpired, "BR-09", "The pending booking has expired and cannot be confirmed.");
        }
    }

    public void Confirm(DateTimeOffset now)
    {
        EnsureCanConfirm(now);
        Move(BookingStatus.Confirmed, now);
        _domainEvents.Add(new BookingWasConfirmed(TenantId, Id, MemberId, Price.Total, Price.Currency.ToString()));
    }

    /// <summary>
    /// Saga step 1: the member asked to confirm, so the payment is requested. Returns false when it was already requested (a repeated confirm changes nothing).
    /// Paso 1 de la saga: el miembro pidió confirmar, así que se pide el pago. Retorna false si ya se había pedido (un confirmar repetido no cambia nada).
    /// </summary>
    public bool RequestPayment(DateTimeOffset now)
    {
        EnsureCanConfirm(now);
        if (PaymentStatus != PaymentStatus.None)
        {
            return false;
        }

        PaymentStatus = PaymentStatus.AwaitingPayment;
        PaymentKey = Guid.NewGuid();
        return true;
    }

    /// <summary>Saga step 3 (approved): remembers the invoice number; the caller confirms the booking. / Paso 3 de la saga (aprobado): recuerda el número de factura; quien llama confirma la reserva.</summary>
    public void RecordPaid(string invoiceNumber)
    {
        PaymentStatus = PaymentStatus.Paid;
        InvoiceNumber = invoiceNumber;
    }

    /// <summary>Compensation: the payment failed, so the booking is cancelled and the space released. / Compensación: el pago falló, así que la reserva se cancela y el espacio se libera.</summary>
    public void RecordPaymentFailed(PaymentStatus failure, string reason, DateTimeOffset now)
    {
        PaymentStatus = failure;
        if (Status == BookingStatus.Pending)
        {
            Cancel(now, reason);
        }
    }

    /// <summary>Compensation: paid but no longer confirmable; the charge must be returned. / Compensación: pagada pero ya no confirmable; hay que devolver el cobro.</summary>
    public void BeginRefund() => PaymentStatus = PaymentStatus.Refunding;

    public void RecordRefunded() => PaymentStatus = PaymentStatus.Refunded;

    /// <summary>
    /// BR-07: the space went into maintenance. Marks a live booking that has not started yet; returns false (and changes nothing) for any other booking.
    /// BR-07: el espacio entró en mantenimiento. Marca una reserva viva que aún no empezó; retorna false (sin cambiar nada) para cualquier otra.
    /// </summary>
    public bool FlagForRelocation(DateTimeOffset now)
    {
        if (!IsActiveAt(now) || Status == BookingStatus.CheckedIn || Interval.Start <= now)
        {
            return false;
        }

        NeedsRelocation = true;
        return true;
    }

    /// <summary>BR-07: maintenance ended before the booking was moved, so it stays where it is. / BR-07: terminó el mantenimiento antes de mover la reserva, así que se queda donde está.</summary>
    public void ClearRelocationFlag() => NeedsRelocation = false;

    /// <summary>
    /// BR-57: moves the booking to another space, keeping interval, price and payment. Only a booking marked for relocation can move.
    /// BR-57: mueve la reserva a otro espacio, conservando horario, precio y pago. Solo puede moverse una reserva marcada para reubicar.
    /// </summary>
    internal void RelocateTo(SpaceId target)
    {
        if (!NeedsRelocation)
        {
            throw new DomainException(DomainErrorCode.InvalidStateTransition, "BR-57", "Only a booking marked for relocation can be moved.");
        }

        SpaceId = target;
        NeedsRelocation = false;
    }

    public void CheckIn(DateTimeOffset now)
    {
        Require(Status == BookingStatus.Confirmed, BookingStatus.CheckedIn);
        if (now < Interval.Start - CheckInOpensBefore)
        {
            throw new DomainException(DomainErrorCode.CheckInTooEarly, "BR-11", "Check-in opens 15 minutes before the start.");
        }

        if (now > Interval.Start + CheckInClosesAfter)
        {
            throw new DomainException(DomainErrorCode.CheckInWindowClosed, "BR-11", "Check-in closes 30 minutes after the start.");
        }

        Move(BookingStatus.CheckedIn, now);
    }

    public void Complete(DateTimeOffset now)
    {
        Require(Status == BookingStatus.CheckedIn, BookingStatus.Completed);
        Move(BookingStatus.Completed, now);
    }

    public void Cancel(DateTimeOffset now, string reason, RefundDecision? refund = null)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(reason);
        Require(Status is BookingStatus.Pending or BookingStatus.Confirmed, BookingStatus.Cancelled);
        CancellationReason = reason;
        Refund = refund;
        Move(BookingStatus.Cancelled, now);
        _domainEvents.Add(new BookingWasCancelled(TenantId, Id, MemberId, reason, refund?.Amount ?? 0m));
    }

    /// <summary>
    /// Pending booking not confirmed in time: releases the space (BR-09).
    /// Reserva Pendiente no confirmada a tiempo: libera el espacio (BR-09).
    /// </summary>
    public void Expire(DateTimeOffset now)
    {
        Require(Status == BookingStatus.Pending, BookingStatus.Expired);
        if (now < ExpiresAt)
        {
            throw new DomainException(DomainErrorCode.InvalidStateTransition, "BR-09", "The pending booking has not expired yet.");
        }

        Move(BookingStatus.Expired, now);
    }

    /// <summary>
    /// Confirmed booking without check-in once the window has closed (BR-11).
    /// Reserva Confirmada sin check-in una vez cerrada la ventana (BR-11).
    /// </summary>
    public void MarkNoShow(DateTimeOffset now, RefundDecision? refund = null)
    {
        Require(Status == BookingStatus.Confirmed, BookingStatus.NoShow);
        if (now <= Interval.Start + CheckInClosesAfter)
        {
            throw new DomainException(DomainErrorCode.InvalidStateTransition, "BR-11", "The check-in window is still open.");
        }

        Refund = refund;
        Move(BookingStatus.NoShow, now);
    }

    private void Require(bool allowed, BookingStatus target)
    {
        if (!allowed)
        {
            throw new DomainException(
                DomainErrorCode.InvalidStateTransition,
                "STATE",
                $"Cannot move a booking from {Status} to {target}.");
        }
    }

    private void Move(BookingStatus target, DateTimeOffset now)
    {
        Status = target;
        if (target != BookingStatus.Confirmed)
        {
            NeedsRelocation = false; // a finished or started booking is never moved (BR-57) / una reserva terminada o iniciada no se mueve (BR-57)
        }

        _history.Add(new StatusChange(target, now.ToUniversalTime()));
    }
}
