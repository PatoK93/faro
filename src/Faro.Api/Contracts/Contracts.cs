#pragma warning disable CA1515 // Public so the minimal API validation generator discovers them. / Públicos para que el generador de validación de minimal APIs los descubra.
using System.ComponentModel.DataAnnotations;
using Faro.Domain;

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
    [property: Required, EmailAddress] string Email);

public sealed record MemberResponse(Guid Id, string Name, string Email);

public sealed record CreateBookingRequest(
    Guid MemberId,
    Guid SpaceId,
    DateTimeOffset Start,
    DateTimeOffset End,
    [property: Range(1, 500)] int Attendees = 1);

public sealed record CancelBookingRequest([property: Required, StringLength(200)] string Reason);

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
    string? CancellationReason);

public sealed record SlotResponse(DateTimeOffset Start, DateTimeOffset End);

/// <summary>Free slots of one space, in the time zone of its location. / Franjas libres de un espacio, en la zona horaria de su sede.</summary>
public sealed record SpaceAvailabilityResponse(Guid SpaceId, string SpaceName, Guid LocationId, string TimeZone, IReadOnlyList<SlotResponse> Slots);

public sealed record AvailabilityResponse(DateOnly Date, int DurationMinutes, IReadOnlyList<SpaceAvailabilityResponse> Spaces);

public sealed record PagedResult<T>(IReadOnlyList<T> Items, int Page, int PageSize, int Total);

internal static class Mapping
{
    public static TenantResponse ToResponse(this Tenant t) =>
        new(t.Id.Value, t.Name, t.Currency, t.VatRate, (int)t.CleaningBuffer.TotalMinutes, t.Status);

    public static LocationResponse ToResponse(this Location l) => new(l.Id.Value, l.Name, l.Address, l.TimeZone.Id, l.Status);

    public static SpaceResponse ToResponse(this Space s) =>
        new(s.Id.Value, s.LocationId.Value, s.Name, s.Type, s.Capacity, s.HourlyRate, s.Attributes, s.Status);

    public static MemberResponse ToResponse(this Member m) => new(m.Id.Value, m.Name, m.Email);

    public static BookingResponse ToResponse(this Booking b) =>
        new(b.Id.Value, b.SpaceId.Value, b.MemberId.Value, b.Interval.Start, b.Interval.End, b.Attendees, b.Status, b.CreatedAt, b.ExpiresAt, b.CancellationReason);
}
