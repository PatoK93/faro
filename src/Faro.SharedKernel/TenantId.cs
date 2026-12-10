namespace Faro.SharedKernel;

// Public identifiers are random GUIDs so they never reveal internal sequence (BR-41).
// Los identificadores públicos son GUID aleatorios para no revelar la secuencia interna (BR-41).

public readonly record struct TenantId(Guid Value)
{
    public static TenantId New() => new(Guid.NewGuid());

    public override string ToString() => Value.ToString();
}
