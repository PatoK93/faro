namespace Faro.SharedKernel;

/// <summary>
/// Stable, typed error codes: one per violated business rule (UC-01, UC-12).
/// Códigos de error tipados y estables: uno por regla de negocio violada (UC-01, UC-12).
/// </summary>
public enum DomainErrorCode
{
    // Reservations and availability
    // Reservas y disponibilidad
    InvalidDuration,              // BR-02
    DurationExceedsMaximum,       // BR-03
    OutsideOpeningHours,          // BR-04
    TooSoon,                      // BR-05
    TooFarInAdvance,              // BR-05
    SpaceNotAvailable,            // BR-06
    SpaceUnderMaintenance,        // BR-07
    MemberHasOverlappingBooking,  // BR-08
    BookingExpired,               // BR-09, BR-10
    MemberBlocked,                // BR-10
    CheckInTooEarly,              // BR-11
    CheckInWindowClosed,          // BR-11
    CapacityExceeded,             // BR-12
    InvalidAttendees,             // BR-12
    InvalidRelocationTarget,      // BR-57

    // Multi-tenant
    CrossTenantOperation,         // BR-40
    TenantSuspended,              // BR-42

    // State machine and lookups
    // Máquina de estados y búsquedas
    InvalidStateTransition,
    SpaceNotFound,
    LocationNotFound,

    // Catalog (UC-10) / Catálogo (UC-10)
    SpaceInactive,
    LocationInactive,

    // Pricing (BR-22 to BR-24) / Precios (BR-22 a BR-24)
    PlanNotFound,
    PromoCodeInvalid,             // BR-24
    PromoCodeExhausted,           // BR-24

    // Billing (BR-52) / Facturación (BR-52)
    InvalidCreditNote,            // BR-52
}

/// <summary>
/// A business rule was violated. Carries a stable code and the rule id (for example "BR-06").
/// Se violó una regla de negocio. Lleva un código estable y el id de la regla (por ejemplo "BR-06").
/// </summary>
public sealed class DomainException : Exception
{
    public DomainException()
    {
        Rule = string.Empty;
    }

    public DomainException(string message)
        : base(message)
    {
        Rule = string.Empty;
    }

    public DomainException(string message, Exception innerException)
        : base(message, innerException)
    {
        Rule = string.Empty;
    }

    public DomainException(DomainErrorCode code, string rule, string message)
        : base(message)
    {
        Code = code;
        Rule = rule;
    }

    public DomainErrorCode Code { get; }

    public string Rule { get; }
}
