namespace Faro.Tenants.Domain;

/// <summary>
/// Physical site with address, time zone and opening hours.
/// Local físico con dirección, zona horaria y horario de atención.
/// </summary>
public sealed class Location
{
    // Parameterless constructor for the persistence layer (EF Core materializes through it). / Constructor sin parámetros para la capa de persistencia (EF Core materializa por él).
    private Location()
    {
        Name = null!;
        Address = null!;
        TimeZone = null!;
        OpeningHours = null!;
    }

    internal Location(
        LocationId id,
        TenantId tenantId,
        string name,
        string address,
        TimeZoneInfo timeZone,
        OpeningHours openingHours)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(name);
        ArgumentException.ThrowIfNullOrWhiteSpace(address);
        ArgumentNullException.ThrowIfNull(timeZone);
        ArgumentNullException.ThrowIfNull(openingHours);

        Id = id;
        TenantId = tenantId;
        Name = name;
        Address = address;
        TimeZone = timeZone;
        OpeningHours = openingHours;
        Status = LocationStatus.Active;
    }

    public LocationId Id { get; }

    public TenantId TenantId { get; }

    public string Name { get; private set; }

    public string Address { get; private set; }

    public TimeZoneInfo TimeZone { get; }

    public OpeningHours OpeningHours { get; private set; }

    public LocationStatus Status { get; private set; }

    /// <summary>
    /// True when the interval fits in one local day inside the opening hours (BR-04).
    /// Verdadero si el intervalo cabe en un mismo día local dentro del horario de atención (BR-04).
    /// </summary>
    public bool IsOpenDuring(TimeInterval interval)
    {
        var start = TimeZoneInfo.ConvertTime(interval.Start, TimeZone);
        var end = TimeZoneInfo.ConvertTime(interval.End, TimeZone);
        if (start.Date != end.Date)
        {
            return false;
        }

        return OpeningHours.Contains(start.DayOfWeek, TimeOnly.FromTimeSpan(start.TimeOfDay), TimeOnly.FromTimeSpan(end.TimeOfDay));
    }

    /// <summary>
    /// UC-10: edits the catalog data. The time zone does not change (it anchors every booking).
    /// UC-10: edita los datos del catálogo. La zona horaria no cambia (ancla todas las reservas).
    /// </summary>
    public void Update(string name, string address, OpeningHours openingHours)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(name);
        ArgumentException.ThrowIfNullOrWhiteSpace(address);
        ArgumentNullException.ThrowIfNull(openingHours);

        Name = name;
        Address = address;
        OpeningHours = openingHours;
    }

    /// <summary>
    /// UC-10: logical delete. Its spaces take no new bookings.
    /// UC-10: baja lógica. Sus espacios no admiten reservas nuevas.
    /// </summary>
    public void Deactivate() => Status = LocationStatus.Inactive;

    public void Activate() => Status = LocationStatus.Active;
}
