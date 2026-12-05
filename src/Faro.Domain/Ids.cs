namespace Faro.Domain;

// Public identifiers are random GUIDs so they never reveal internal sequence (BR-41).
// Los identificadores públicos son GUID aleatorios para no revelar la secuencia interna (BR-41).

public readonly record struct TenantId(Guid Value)
{
    public static TenantId New() => new(Guid.NewGuid());

    public override string ToString() => Value.ToString();
}

public readonly record struct LocationId(Guid Value)
{
    public static LocationId New() => new(Guid.NewGuid());

    public override string ToString() => Value.ToString();
}

public readonly record struct SpaceId(Guid Value)
{
    public static SpaceId New() => new(Guid.NewGuid());

    public override string ToString() => Value.ToString();
}

public readonly record struct MemberId(Guid Value)
{
    public static MemberId New() => new(Guid.NewGuid());

    public override string ToString() => Value.ToString();
}

public readonly record struct PlanId(Guid Value)
{
    public static PlanId New() => new(Guid.NewGuid());

    public override string ToString() => Value.ToString();
}

public readonly record struct BookingId(Guid Value)
{
    public static BookingId New() => new(Guid.NewGuid());

    public override string ToString() => Value.ToString();
}
