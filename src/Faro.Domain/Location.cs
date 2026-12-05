namespace Faro.Domain;

/// <summary>
/// Physical site with address, time zone and opening hours.
/// Local físico con dirección, zona horaria y horario de atención.
/// </summary>
public sealed class Location
{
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
    }

    public LocationId Id { get; }

    public TenantId TenantId { get; }

    public string Name { get; }

    public string Address { get; }

    public TimeZoneInfo TimeZone { get; }

    public OpeningHours OpeningHours { get; }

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
}
