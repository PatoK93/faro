namespace Faro.Tenants.Domain;

/// <summary>
/// Operating company. Aggregate root for its locations and spaces; boundary of data isolation (BR-40).
/// Empresa operadora. Raíz de agregado de sus sedes y espacios; límite del aislamiento de datos (BR-40).
/// </summary>
public sealed class Tenant
{
    private readonly List<Location> _locations = [];
    private readonly List<Space> _spaces = [];
    private readonly List<Plan> _plans = [];
    private readonly List<PromoCode> _promoCodes = [];

    // Parameterless constructor for the persistence layer (EF Core materializes through it). / Constructor sin parámetros para la capa de persistencia (EF Core materializa por él).
    private Tenant() => Name = null!;

    public Tenant(TenantId id, string name, Currency currency, decimal vatRate = 0.21m, int cleaningBufferMinutes = 10)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(name);
        ArgumentOutOfRangeException.ThrowIfNegative(vatRate);
        ArgumentOutOfRangeException.ThrowIfNegative(cleaningBufferMinutes);

        Id = id;
        Name = name;
        Currency = currency;
        VatRate = vatRate;
        CleaningBuffer = TimeSpan.FromMinutes(cleaningBufferMinutes);
        Status = TenantStatus.Active;
    }

    public TenantId Id { get; }

    public string Name { get; }

    public Currency Currency { get; }

    /// <summary>
    /// VAT rate as a fraction (0.21 = 21%). Defined by the tenant (BR-28).
    /// Alícuota de IVA como fracción (0.21 = 21%). La define el tenant (BR-28).
    /// </summary>
    public decimal VatRate { get; }

    /// <summary>
    /// Cleaning buffer applied after meeting rooms (BR-06). Default 10 minutes.
    /// Buffer de limpieza posterior a las salas de reunión (BR-06). Por defecto 10 minutos.
    /// </summary>
    public TimeSpan CleaningBuffer { get; }

    public TenantStatus Status { get; private set; }

    /// <summary>Cancellation policy in force: BR-30 tiers by default. / Política de cancelación vigente: tramos de BR-30 por defecto.</summary>
    public CancellationPolicy CancellationPolicy { get; private set; } = CancellationPolicy.Default;

    public void ChangeCancellationPolicy(CancellationPolicy policy)
    {
        ArgumentNullException.ThrowIfNull(policy);
        CancellationPolicy = policy;
    }

    public IReadOnlyList<Location> Locations => _locations;

    public IReadOnlyList<Space> Spaces => _spaces;

    public IReadOnlyList<Plan> Plans => _plans;

    public IReadOnlyList<PromoCode> PromoCodes => _promoCodes;

    public Location AddLocation(string name, string address, TimeZoneInfo timeZone, OpeningHours openingHours)
    {
        var location = new Location(LocationId.New(), Id, name, address, timeZone, openingHours);
        _locations.Add(location);
        return location;
    }

    public Space AddSpace(
        LocationId locationId,
        string name,
        SpaceType type,
        int capacity,
        decimal hourlyRate,
        SpaceAttributes attributes = SpaceAttributes.None)
    {
        GetLocation(locationId);
        var space = new Space(SpaceId.New(), Id, locationId, name, type, capacity, hourlyRate, attributes);
        _spaces.Add(space);
        return space;
    }

    public Plan AddPlan(string name, decimal monthlyPrice, decimal includedRoomHours, decimal discountRate, decimal? freeCancellationHours = null)
    {
        var plan = new Plan(PlanId.New(), Id, name, monthlyPrice, includedRoomHours, discountRate, freeCancellationHours);
        _plans.Add(plan);
        return plan;
    }

    public PromoCode AddPromoCode(string code, decimal discountRate, DateTimeOffset validFrom, DateTimeOffset validUntil, int maxUses)
    {
        var promo = new PromoCode(code, discountRate, validFrom, validUntil, maxUses);
        if (_promoCodes.Exists(p => p.Code == promo.Code))
        {
            throw new ArgumentException($"The promo code {promo.Code} already exists in this tenant.", nameof(code));
        }

        _promoCodes.Add(promo);
        return promo;
    }

    public Plan GetPlan(PlanId id) =>
        _plans.Find(p => p.Id == id)
        ?? throw new DomainException(DomainErrorCode.PlanNotFound, "BR-40", $"Plan {id} does not exist in this tenant.");

    /// <summary>
    /// Finds a promo code by text, ignoring case; null when it does not exist.
    /// Busca un código promocional por texto, sin distinguir mayúsculas; null si no existe.
    /// </summary>
    public PromoCode? FindPromoCode(string code) =>
        _promoCodes.Find(p => string.Equals(p.Code, code?.Trim(), StringComparison.OrdinalIgnoreCase));

    public Location GetLocation(LocationId id) =>
        _locations.Find(l => l.Id == id)
        ?? throw new DomainException(DomainErrorCode.LocationNotFound, "BR-40", $"Location {id} does not exist in this tenant.");

    public Space GetSpace(SpaceId id) =>
        _spaces.Find(s => s.Id == id)
        ?? throw new DomainException(DomainErrorCode.SpaceNotFound, "BR-40", $"Space {id} does not exist in this tenant.");

    /// <summary>
    /// A suspended tenant blocks new reservations but keeps its data (BR-42).
    /// Un tenant suspendido bloquea reservas nuevas pero conserva sus datos (BR-42).
    /// </summary>
    public void Suspend() => Status = TenantStatus.Suspended;

    public void Reactivate() => Status = TenantStatus.Active;
}
