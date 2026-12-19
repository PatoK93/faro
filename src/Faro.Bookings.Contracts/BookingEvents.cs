using Faro.Mediation;

namespace Faro.Bookings.Contracts;

// Public contract of the Bookings module: the only thing Billing and Notifications may see of it (UC-52, UC-53). Plain values only,
// no domain types, so an event can later travel over a queue without changing shape (v0.9).
// Contrato público del módulo Reservas: lo único que Facturación y Notificaciones pueden ver de él (UC-52, UC-53). Solo valores
// simples, sin tipos de dominio, para que un evento pueda viajar luego por una cola sin cambiar de forma (v0.9).

/// <summary>A booking was confirmed (BR-10). / Una reserva se confirmó (BR-10).</summary>
public sealed record BookingConfirmed(Guid TenantId, Guid BookingId, Guid MemberId, decimal Total, string Currency) : INotification;

/// <summary>A booking was cancelled; <paramref name="RefundAmount"/> is what the refund rule decided. / Una reserva se canceló; <paramref name="RefundAmount"/> es lo que decidió la regla de reembolso.</summary>
public sealed record BookingCancelled(Guid TenantId, Guid BookingId, Guid MemberId, string Reason, decimal RefundAmount) : INotification;
