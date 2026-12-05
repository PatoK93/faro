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
