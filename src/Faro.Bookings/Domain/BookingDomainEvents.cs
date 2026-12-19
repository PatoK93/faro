using Faro.SharedKernel;

namespace Faro.Bookings.Domain;

/// <summary>The aggregate confirmed itself (BR-10). / El agregado se confirmó (BR-10).</summary>
public sealed record BookingWasConfirmed(TenantId TenantId, BookingId BookingId, MemberId MemberId, decimal Total, string Currency) : IDomainEvent;

/// <summary>The aggregate cancelled itself; <paramref name="RefundAmount"/> is what the refund rule decided (0 when none). / El agregado se canceló; <paramref name="RefundAmount"/> es lo que decidió la regla de reembolso (0 si no hubo).</summary>
public sealed record BookingWasCancelled(TenantId TenantId, BookingId BookingId, MemberId MemberId, string Reason, decimal RefundAmount) : IDomainEvent;
