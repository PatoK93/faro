namespace Faro.Tenants.Domain;

/// <summary>
/// End customer of a tenant. Aggregate root.
/// Cliente final de un tenant. Raíz de agregado.
/// </summary>
public sealed class Member
{
    // Parameterless constructor for the persistence layer (EF Core materializes through it). / Constructor sin parámetros para la capa de persistencia (EF Core materializa por él).
    private Member()
    {
        Name = null!;
        Email = null!;
    }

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

    /// <summary>BR-31: 3 no-shows inside this window block the member. / BR-31: 3 no-shows dentro de esta ventana bloquean al miembro.</summary>
    public static readonly TimeSpan NoShowWindow = TimeSpan.FromDays(30);

    public const int NoShowLimit = 3;

    public static readonly TimeSpan BlockDuration = TimeSpan.FromDays(7);

    private readonly List<DateTimeOffset> _recentNoShows = [];
    private readonly List<UnblockRecord> _unblocks = [];

    public int NoShowCount { get; private set; }

    /// <summary>Reception unblocks with the reason on record (BR-31). / Recepción levanta el bloqueo con el motivo registrado (BR-31).</summary>
    public IReadOnlyList<UnblockRecord> Unblocks => _unblocks;

    /// <summary>Changes or removes the plan (BR-22, BR-23). / Cambia o quita el plan (BR-22, BR-23).</summary>
    public void ChangePlan(PlanId? planId) => PlanId = planId;

    /// <summary>
    /// Booking block end (BR-31). The blocking policy itself arrives with the cancellation release.
    /// Fin del bloqueo para reservar (BR-31). La política que bloquea llega con el release de cancelación.
    /// </summary>
    public DateTimeOffset? BlockedUntil { get; private set; }

    public bool IsBlockedAt(DateTimeOffset now) => BlockedUntil is { } until && now < until;

    /// <summary>
    /// Counts a no-show. The third one inside 30 days blocks new bookings for 7 days (BR-31).
    /// Cuenta un no-show. El tercero dentro de 30 días bloquea reservas nuevas por 7 días (BR-31).
    /// </summary>
    public void RegisterNoShow(DateTimeOffset now)
    {
        NoShowCount++;
        _recentNoShows.Add(now.ToUniversalTime());
        _recentNoShows.RemoveAll(at => at <= now - NoShowWindow);
        if (_recentNoShows.Count >= NoShowLimit)
        {
            BlockUntil(now + BlockDuration);
        }
    }

    public void BlockUntil(DateTimeOffset until) => BlockedUntil = until.ToUniversalTime();

    /// <summary>
    /// Lifts the block (BR-31). The reason is recorded and the counted no-shows are cleared, so the same ones do not block again.
    /// Levanta el bloqueo (BR-31). Se registra el motivo y se borran los no-shows contados, para que los mismos no bloqueen de nuevo.
    /// </summary>
    public void Unblock(string reason, DateTimeOffset now)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(reason);
        BlockedUntil = null;
        _recentNoShows.Clear();
        _unblocks.Add(new UnblockRecord(reason, now.ToUniversalTime()));
    }
}

public sealed record UnblockRecord(string Reason, DateTimeOffset At);
