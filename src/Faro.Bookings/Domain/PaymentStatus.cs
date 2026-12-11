namespace Faro.Bookings.Domain;

/// <summary>
/// Where a booking is in the payment saga (UC-60 to UC-62). The booking stays Pending while AwaitingPayment and only becomes Confirmed once the payment is approved.
/// Dónde está una reserva en la saga de pago (UC-60 a UC-62). La reserva sigue Pendiente mientras espera el pago y solo pasa a Confirmada cuando el pago se aprueba.
/// </summary>
public enum PaymentStatus
{
    /// <summary>Confirmation not requested yet. / Confirmación no pedida todavía.</summary>
    None,

    /// <summary>The charge was requested to Billing; waiting for its answer. / Se pidió el cobro a Facturación; esperando su respuesta.</summary>
    AwaitingPayment,

    Paid,

    /// <summary>The provider declined; the booking was cancelled (compensation). / El proveedor rechazó; la reserva se canceló (compensación).</summary>
    Rejected,

    /// <summary>The provider never answered; the booking was cancelled (compensation). / El proveedor nunca respondió; la reserva se canceló (compensación).</summary>
    TimedOut,

    /// <summary>It was paid but the booking could no longer be confirmed; the charge is being given back (compensation). / Se pagó pero la reserva ya no pudo confirmarse; se está devolviendo el cobro (compensación).</summary>
    Refunding,

    Refunded,
}
