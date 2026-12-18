namespace Faro.Bookings.Contracts;

// Analytics contract of the Bookings module (UC-191, UC-192): one event per booking status change, sent through the outbox to analytics.events and read by
// faro-analytics. Ids, business values and catalog names only: no member name, email or free text (NFR-100). The shape is versioned: a breaking change makes a new
// version of the message, never an edit of this one. See docs/analytics-events.md.
// Contrato de analytics del módulo Reservas (UC-191, UC-192): un evento por cada cambio de estado de una reserva, enviado por el outbox a analytics.events y leído
// por faro-analytics. Solo ids, valores de negocio y nombres del catálogo: sin nombre, correo ni texto libre del miembro (NFR-100). La forma está versionada: un
// cambio incompatible crea una versión nueva del mensaje, nunca edita esta. Ver docs/analytics-events.md.

/// <summary>Queue read by faro-analytics. / Cola que lee faro-analytics.</summary>
public static class AnalyticsQueues
{
    public const string Events = "analytics.events";
}

/// <summary>Status names used in <see cref="BookingStatusChanged.Status"/>. / Nombres de estado usados en <see cref="BookingStatusChanged.Status"/>.</summary>
public static class AnalyticsStatus
{
    public const string Confirmed = "Confirmed";
    public const string CheckedIn = "CheckedIn";
    public const string Cancelled = "Cancelled";
    public const string Expired = "Expired";
    public const string NoShow = "NoShow";
}

/// <summary>
/// A booking changed status. <paramref name="StartsAt"/> and <paramref name="EndsAt"/> are UTC; amounts are in <paramref name="Currency"/>;
/// <paramref name="RefundAmount"/> is 0 unless the change is a cancellation that refunds.
/// Una reserva cambió de estado. <paramref name="StartsAt"/> y <paramref name="EndsAt"/> son UTC; los importes están en <paramref name="Currency"/>;
/// <paramref name="RefundAmount"/> es 0 salvo una cancelación que reembolsa.
/// </summary>
public sealed record BookingStatusChanged(
    Guid TenantId,
    Guid BookingId,
    Guid MemberId,
    Guid LocationId,
    string LocationName,
    Guid SpaceId,
    string SpaceName,
    string SpaceType,
    string Status,
    DateTimeOffset StartsAt,
    DateTimeOffset EndsAt,
    int Attendees,
    decimal Net,
    decimal Vat,
    decimal Total,
    string Currency,
    decimal RefundAmount,
    DateTimeOffset OccurredAt);
