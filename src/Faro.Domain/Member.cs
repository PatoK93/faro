namespace Faro.Domain;

/// <summary>
/// End customer of a tenant. Aggregate root.
/// Cliente final de un tenant. Raíz de agregado.
/// </summary>
public sealed class Member
{
    public Member(MemberId id, TenantId tenantId, string name, string email, string? document = null, PlanId? planId = null)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(name);
        ArgumentException.ThrowIfNullOrWhiteSpace(email);

        Id = id;
        TenantId = tenantId;
        Name = name;
        Email = email;
        Document = document;
        PlanId = planId;
    }

    public MemberId Id { get; }

    public TenantId TenantId { get; }

    public string Name { get; }

    public string Email { get; }

    public string? Document { get; }

    public PlanId? PlanId { get; private set; }

    public int NoShowCount { get; private set; }

    /// <summary>Changes or removes the plan (BR-22, BR-23). / Cambia o quita el plan (BR-22, BR-23).</summary>
    public void ChangePlan(PlanId? planId) => PlanId = planId;

    /// <summary>
    /// Booking block end (BR-31). The blocking policy itself arrives with the cancellation release.
    /// Fin del bloqueo para reservar (BR-31). La política que bloquea llega con el release de cancelación.
    /// </summary>
    public DateTimeOffset? BlockedUntil { get; private set; }

    public bool IsBlockedAt(DateTimeOffset now) => BlockedUntil is { } until && now < until;

    public void RegisterNoShow() => NoShowCount++;

    public void BlockUntil(DateTimeOffset until) => BlockedUntil = until.ToUniversalTime();

    public void Unblock() => BlockedUntil = null;
}
