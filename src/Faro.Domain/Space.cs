namespace Faro.Domain;

/// <summary>
/// Bookable resource inside a location.
/// Recurso reservable dentro de una sede.
/// </summary>
public sealed class Space
{
    internal Space(
        SpaceId id,
        TenantId tenantId,
        LocationId locationId,
        string name,
        SpaceType type,
        int capacity,
        decimal hourlyRate,
        SpaceAttributes attributes)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(name);
        ArgumentOutOfRangeException.ThrowIfLessThan(capacity, 1);
        ArgumentOutOfRangeException.ThrowIfNegative(hourlyRate);

        Id = id;
        TenantId = tenantId;
        LocationId = locationId;
        Name = name;
        Type = type;
        Capacity = capacity;
        HourlyRate = hourlyRate;
        Attributes = attributes;
        Status = SpaceStatus.Active;
    }

    public SpaceId Id { get; }

    public TenantId TenantId { get; }

    public LocationId LocationId { get; }

    public string Name { get; }

    public SpaceType Type { get; }

    public int Capacity { get; }

    /// <summary>
    /// Base hourly rate, VAT excluded, in the tenant currency.
    /// Tarifa base por hora, sin IVA, en la moneda del tenant.
    /// </summary>
    public decimal HourlyRate { get; }

    public SpaceAttributes Attributes { get; }

    public SpaceStatus Status { get; private set; }

    public bool IsMeetingRoom => Type == SpaceType.MeetingRoom;

    public void StartMaintenance() => Status = SpaceStatus.UnderMaintenance;

    public void EndMaintenance() => Status = SpaceStatus.Active;
}
