namespace Faro.Tenants.Domain;

/// <summary>
/// Bookable resource inside a location.
/// Recurso reservable dentro de una sede.
/// </summary>
public sealed class Space
{
    // Parameterless constructor for the persistence layer (EF Core materializes through it). / Constructor sin parámetros para la capa de persistencia (EF Core materializa por él).
    private Space() => Name = null!;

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

    public string Name { get; private set; }

    public SpaceType Type { get; }

    public int Capacity { get; private set; }

    /// <summary>
    /// Base hourly rate, VAT excluded, in the tenant currency.
    /// Tarifa base por hora, sin IVA, en la moneda del tenant.
    /// </summary>
    public decimal HourlyRate { get; private set; }

    public SpaceAttributes Attributes { get; private set; }

    public SpaceStatus Status { get; private set; }

    public bool IsMeetingRoom => Type == SpaceType.MeetingRoom;

    public void StartMaintenance() => Status = SpaceStatus.UnderMaintenance;

    public void EndMaintenance() => Status = SpaceStatus.Active;

    /// <summary>
    /// UC-10: edits the catalog data. Type and location do not change; existing bookings keep their data.
    /// UC-10: edita los datos del catálogo. El tipo y la sede no cambian; las reservas existentes conservan sus datos.
    /// </summary>
    public void Update(string name, int capacity, decimal hourlyRate, SpaceAttributes attributes)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(name);
        ArgumentOutOfRangeException.ThrowIfLessThan(capacity, 1);
        ArgumentOutOfRangeException.ThrowIfNegative(hourlyRate);

        Name = name;
        Capacity = capacity;
        HourlyRate = hourlyRate;
        Attributes = attributes;
    }

    /// <summary>
    /// UC-10: logical delete. Bookings already made stay as they are.
    /// UC-10: baja lógica. Las reservas ya hechas quedan como están.
    /// </summary>
    public void Deactivate() => Status = SpaceStatus.Inactive;

    public void Activate() => Status = SpaceStatus.Active;
}
