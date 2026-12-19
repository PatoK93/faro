#pragma warning disable CA1515 // Public so the minimal API validation generator discovers them. / Públicos para que el generador de validación de minimal APIs los descubra.
using System.ComponentModel.DataAnnotations;

namespace Faro.Api.Contracts;

// Request and response shapes of API v1. Domain types never leave the API: DTOs only.
// Formas de request y response de la API v1. Los tipos de dominio no salen de la API: solo DTO.

public sealed record CreateTenantRequest(
    [property: Required, StringLength(100)] string Name,
    Currency Currency,
    [property: Range(0, 1)] decimal VatRate = 0.21m,
    [property: Range(0, 120)] int CleaningBufferMinutes = 10);

public sealed record TenantResponse(Guid Id, string Name, Currency Currency, decimal VatRate, int CleaningBufferMinutes, TenantStatus Status);

public sealed record CreateLocationRequest(
    [property: Required, StringLength(100)] string Name,
    [property: Required, StringLength(200)] string Address,
    [property: Required] string TimeZone,
    [property: Required, MinLength(1)] System.Collections.ObjectModel.Collection<DayOfWeek> OpenDays,
    TimeOnly Open,
    TimeOnly Close);

public sealed record UpdateLocationRequest(
    [property: Required, StringLength(100)] string Name,
    [property: Required, StringLength(200)] string Address,
    [property: Required, MinLength(1)] System.Collections.ObjectModel.Collection<DayOfWeek> OpenDays,
    TimeOnly Open,
    TimeOnly Close);

public sealed record LocationResponse(Guid Id, string Name, string Address, string TimeZone, LocationStatus Status);

public sealed record CreateSpaceRequest(
    Guid LocationId,
    [property: Required, StringLength(100)] string Name,
    SpaceType Type,
    [property: Range(1, 500)] int Capacity,
    [property: Range(0, 1_000_000)] decimal HourlyRate,
    SpaceAttributes Attributes = SpaceAttributes.None);

public sealed record UpdateSpaceRequest(
    [property: Required, StringLength(100)] string Name,
    [property: Range(1, 500)] int Capacity,
    [property: Range(0, 1_000_000)] decimal HourlyRate,
    SpaceAttributes Attributes = SpaceAttributes.None);

public sealed record SpaceResponse(
    Guid Id, Guid LocationId, string Name, SpaceType Type, int Capacity, decimal HourlyRate, SpaceAttributes Attributes, SpaceStatus Status);

public sealed record CreateMemberRequest(
    [property: Required, StringLength(100)] string Name,
    [property: Required, EmailAddress] string Email,
    Guid? PlanId = null);

public sealed record MemberResponse(Guid Id, string Name, string Email, Guid? PlanId, int NoShowCount, DateTimeOffset? BlockedUntil);

/// <summary>Tenant cancellation policy tiers in hours (BR-30). / Tramos de la política de cancelación del tenant en horas (BR-30).</summary>
public sealed record CancellationPolicyRequest(
    [property: Range(0, 8760)] decimal FullRefundBeyondHours,
    [property: Range(0, 8760)] decimal PartialRefundFromHours,
    [property: Range(0, 1)] decimal PartialRate);

public sealed record CancellationPolicyResponse(decimal FullRefundBeyondHours, decimal PartialRefundFromHours, decimal PartialRate);

/// <summary>UC-213: the space the booking moves to (BR-57). / UC-213: el espacio al que se mueve la reserva (BR-57).</summary>
public sealed record RelocateBookingRequest(Guid SpaceId);

public sealed record UnblockMemberRequest([property: Required, StringLength(200)] string Reason);

public sealed record CreatePlanRequest(
    [property: Required, StringLength(100)] string Name,
    [property: Range(0, 100_000_000)] decimal MonthlyPrice,
    [property: Range(0, 744)] decimal IncludedRoomHours,
    [property: Range(0, 1)] decimal DiscountRate,
    [property: Range(0, 720)] decimal? FreeCancellationHours = null);

public sealed record PlanResponse(
    Guid Id, string Name, decimal MonthlyPrice, decimal IncludedRoomHours, decimal DiscountRate, decimal? FreeCancellationHours);

public sealed record CreatePromoCodeRequest(
    [property: Required, StringLength(40)] string Code,
    [property: Range(0.0001, 1)] decimal DiscountRate,
    DateTimeOffset ValidFrom,
    DateTimeOffset ValidUntil,
    [property: Range(1, 1_000_000)] int MaxUses);

public sealed record PromoCodeResponse(string Code, decimal DiscountRate, DateTimeOffset ValidFrom, DateTimeOffset ValidUntil, int MaxUses, int Uses);

public sealed record CreateBookingRequest(
    Guid MemberId,
    Guid SpaceId,
    DateTimeOffset Start,
    DateTimeOffset End,
    [property: Range(1, 500)] int Attendees = 1,
    [property: StringLength(40)] string? PromoCode = null);

/// <summary>Why an operator cancels (BR-33). Only staff send it; who cancels comes from the token. / Por qué cancela un operador (BR-33). Solo lo manda el personal; quién cancela sale del token.</summary>
public enum OperatorReason
{
    Maintenance,
    ForceMajeure,
}

public sealed record CancelBookingRequest(
    [property: Required, StringLength(200)] string Reason,
    OperatorReason? OperatorReason = null);

public sealed record RefundResponse(decimal Rate, decimal Amount, string Rule, string Explanation);

public sealed record BookingResponse(
    Guid Id,
    Guid SpaceId,
    Guid MemberId,
    DateTimeOffset Start,
    DateTimeOffset End,
    int Attendees,
    BookingStatus Status,
    DateTimeOffset CreatedAt,
    DateTimeOffset ExpiresAt,
    string? CancellationReason,
    string? PromoCode,
    PriceResponse Price,
    RefundResponse? Refund,
    PaymentStatus PaymentStatus,
    string? InvoiceNumber,
    bool NeedsRelocation);

public sealed record PriceLineResponse(PriceStepKind Kind, string Description, decimal Amount);

/// <summary>Price with every step (BR-25); lines add up exactly to Total. / Precio con cada paso (BR-25); las líneas suman exactamente Total.</summary>
public sealed record PriceResponse(
    Currency Currency, IReadOnlyList<PriceLineResponse> Lines, decimal NetAmount, decimal VatAmount, decimal Total, decimal IncludedHoursCovered);

public sealed record SlotResponse(DateTimeOffset Start, DateTimeOffset End);

/// <summary>Free slots of one space, in the time zone of its location. / Franjas libres de un espacio, en la zona horaria de su sede.</summary>
public sealed record SpaceAvailabilityResponse(Guid SpaceId, string SpaceName, Guid LocationId, string TimeZone, IReadOnlyList<SlotResponse> Slots);

public sealed record AvailabilityResponse(DateOnly Date, int DurationMinutes, IReadOnlyList<SpaceAvailabilityResponse> Spaces);

public sealed record PagedResult<T>(IReadOnlyList<T> Items, int Page, int PageSize, int Total);

/// <summary>Keyset slice: items and the cursor of the next one (null at the end). / Porción por cursor: ítems y cursor de la siguiente (null al final).</summary>
public sealed record CursorPagedResult<T>(IReadOnlyList<T> Items, string? NextCursor);

internal static class Mapping
{
    public static TenantResponse ToResponse(this Tenant t) =>
        new(t.Id.Value, t.Name, t.Currency, t.VatRate, (int)t.CleaningBuffer.TotalMinutes, t.Status);

    public static LocationResponse ToResponse(this Location l) => new(l.Id.Value, l.Name, l.Address, l.TimeZone.Id, l.Status);

    public static SpaceResponse ToResponse(this Space s) =>
        new(s.Id.Value, s.LocationId.Value, s.Name, s.Type, s.Capacity, s.HourlyRate, s.Attributes, s.Status);

    public static MemberResponse ToResponse(this Member m) => new(m.Id.Value, m.Name, m.Email, m.PlanId?.Value, m.NoShowCount, m.BlockedUntil);

    public static CancellationPolicyResponse ToResponse(this CancellationPolicy p) =>
        new((decimal)p.FullRefundBeyond.TotalHours, (decimal)p.PartialRefundFrom.TotalHours, p.PartialRate);

    public static RefundResponse ToResponse(this RefundDecision r) => new(r.Rate, r.Amount, r.Rule, r.Explanation);

    public static PlanResponse ToResponse(this Plan p) => new(p.Id.Value, p.Name, p.MonthlyPrice, p.IncludedRoomHours, p.DiscountRate, p.FreeCancellationHours);

    public static PromoCodeResponse ToResponse(this PromoCode p) => new(p.Code, p.DiscountRate, p.ValidFrom, p.ValidUntil, p.MaxUses, p.Uses);

    public static PriceResponse ToResponse(this PriceBreakdown p) =>
        new(p.Currency, [.. p.Lines.Select(l => new PriceLineResponse(l.Kind, l.Description, l.Amount))], p.NetAmount, p.VatAmount, p.Total, p.IncludedHoursCovered);

    public static SpaceAvailabilityResponse ToResponse(this SpaceAvailability a) =>
        new(a.SpaceId, a.SpaceName, a.LocationId, a.TimeZone, [.. a.Slots.Select(x => new SlotResponse(x.Start, x.End))]);

    public static AvailabilityResponse ToResponse(this AvailabilityResult a) =>
        new(a.Date, a.DurationMinutes, [.. a.Spaces.Select(x => x.ToResponse())]);

    /// <summary>Maps who cancels and why to the domain initiator; an operator needs a reason. / Traduce quién cancela y por qué al iniciador de dominio; un operador necesita motivo.</summary>
    public static CancelInitiator ToInitiator(bool isStaff, OperatorReason? operatorReason) => (isStaff, operatorReason) switch
    {
        (false, _) => CancelInitiator.Member,
        (true, OperatorReason.Maintenance) => CancelInitiator.OperatorMaintenance,
        (true, OperatorReason.ForceMajeure) => CancelInitiator.OperatorForceMajeure,
        _ => throw new BadHttpRequestException("An operator cancellation needs operatorReason (Maintenance or ForceMajeure)."),
    };

    public static BookingResponse ToResponse(this Booking b) =>
        new(b.Id.Value, b.SpaceId.Value, b.MemberId.Value, b.Interval.Start, b.Interval.End, b.Attendees, b.Status, b.CreatedAt, b.ExpiresAt, b.CancellationReason, b.PromoCode, b.Price.ToResponse(), b.Refund?.ToResponse(), b.PaymentStatus, b.InvoiceNumber, b.NeedsRelocation);
}
