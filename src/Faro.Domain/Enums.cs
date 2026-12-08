namespace Faro.Domain;

public enum Currency
{
    Ars,
    Usd,
}

public enum TenantStatus
{
    Active,
    Suspended,
}

public enum SpaceType
{
    FlexDesk,
    DedicatedDesk,
    PrivateOffice,
    MeetingRoom,
    PhoneBooth,
}

public enum SpaceStatus
{
    Active,
    UnderMaintenance,

    /// <summary>Logical delete (UC-10): kept for history, takes no new bookings. / Baja lógica (UC-10): se conserva por historial, no admite reservas nuevas.</summary>
    Inactive,
}

public enum LocationStatus
{
    Active,

    /// <summary>Logical delete (UC-10). / Baja lógica (UC-10).</summary>
    Inactive,
}

[Flags]
public enum SpaceAttributes
{
    None = 0,
    Screen = 1,
    Whiteboard = 2,
    Accessible = 4,
}

public enum BookingStatus
{
    Pending,
    Confirmed,
    CheckedIn,
    Completed,
    Expired,
    Cancelled,
    NoShow,
}
