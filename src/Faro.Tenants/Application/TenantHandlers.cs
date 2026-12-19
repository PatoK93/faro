using Faro.Mediation;
using Microsoft.EntityFrameworkCore;

namespace Faro.Tenants.Application;

// Use cases of the Tenants module (UC-01 to UC-10): one request, one handler. Rules stay in Faro.Tenants.Domain; a handler
// loads, calls the domain and saves.
// Casos de uso del módulo Tenants (UC-01 a UC-10): una solicitud, un manejador. Las reglas viven en Faro.Tenants.Domain;
// un manejador carga, llama al dominio y guarda.

public sealed record CreateTenantCommand(string Name, Currency Currency, decimal VatRate, int CleaningBufferMinutes) : IRequest<Tenant>;

public sealed class CreateTenantHandler(ITenantsDb db) : IRequestHandler<CreateTenantCommand, Tenant>
{
    public async Task<Tenant> Handle(CreateTenantCommand request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        var tenant = new Tenant(TenantId.New(), request.Name, request.Currency, request.VatRate, request.CleaningBufferMinutes);
        db.UseTenant(tenant.Id.Value);
        db.Tenants.Add(tenant);
        await db.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
        return tenant;
    }
}

public sealed record GetTenantQuery(Guid TenantId) : IRequest<Tenant>;

public sealed class GetTenantHandler(ITenantsDb db) : IRequestHandler<GetTenantQuery, Tenant>
{
    public async Task<Tenant> Handle(GetTenantQuery request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        return await db.FindTenantAsync(request.TenantId, cancellationToken).ConfigureAwait(false);
    }
}

public sealed record AddLocationCommand(
    Guid TenantId, string Name, string Address, string TimeZone, IReadOnlyCollection<DayOfWeek> OpenDays, TimeOnly Open, TimeOnly Close) : IRequest<Location>;

public sealed class AddLocationHandler(ITenantsDb db) : IRequestHandler<AddLocationCommand, Location>
{
    public async Task<Location> Handle(AddLocationCommand request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        TimeZoneInfo zone;
        try
        {
            zone = TimeZoneInfo.FindSystemTimeZoneById(request.TimeZone);
        }
        catch (TimeZoneNotFoundException)
        {
            throw new RequestValidationException($"Unknown time zone '{request.TimeZone}'.");
        }

        if (request.Close <= request.Open)
        {
            throw new RequestValidationException("Close must be after Open.");
        }

        var tenant = await db.FindTenantAsync(request.TenantId, cancellationToken).ConfigureAwait(false);
        var location = tenant.AddLocation(request.Name, request.Address, zone, OpeningHours.Uniform(request.OpenDays, request.Open, request.Close));
        await db.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
        return location;
    }
}

public sealed record ListLocationsQuery(Guid TenantId, bool IncludeInactive, int Page, int PageSize) : IRequest<PagedItems<Location>>;

public sealed class ListLocationsHandler(ITenantsDb db) : IRequestHandler<ListLocationsQuery, PagedItems<Location>>
{
    public async Task<PagedItems<Location>> Handle(ListLocationsQuery request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        await db.EnsureTenantAsync(request.TenantId, cancellationToken).ConfigureAwait(false);
        var query = db.Locations.AsNoTracking().Where(l => request.IncludeInactive || l.Status == LocationStatus.Active);
        var total = await query.CountAsync(cancellationToken).ConfigureAwait(false);
        var items = await query.OrderBy(l => l.Name).ThenBy(l => l.Id).Skip((request.Page - 1) * request.PageSize).Take(request.PageSize).ToListAsync(cancellationToken).ConfigureAwait(false);
        return new PagedItems<Location>(items, total);
    }
}

public sealed record GetLocationQuery(Guid TenantId, Guid LocationId) : IRequest<Location>;

public sealed class GetLocationHandler(ITenantsDb db) : IRequestHandler<GetLocationQuery, Location>
{
    public async Task<Location> Handle(GetLocationQuery request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        return await db.FindLocationAsync(request.TenantId, request.LocationId, cancellationToken).ConfigureAwait(false);
    }
}

public sealed record UpdateLocationCommand(
    Guid TenantId, Guid LocationId, string Name, string Address, IReadOnlyCollection<DayOfWeek> OpenDays, TimeOnly Open, TimeOnly Close) : IRequest<Location>;

public sealed class UpdateLocationHandler(ITenantsDb db) : IRequestHandler<UpdateLocationCommand, Location>
{
    public async Task<Location> Handle(UpdateLocationCommand request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        if (request.Close <= request.Open)
        {
            throw new RequestValidationException("Close must be after Open.");
        }

        var location = await db.FindLocationAsync(request.TenantId, request.LocationId, cancellationToken).ConfigureAwait(false);
        location.Update(request.Name, request.Address, OpeningHours.Uniform(request.OpenDays, request.Open, request.Close));
        await db.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
        return location;
    }
}

public sealed record DeactivateLocationCommand(Guid TenantId, Guid LocationId) : IRequest;

public sealed class DeactivateLocationHandler(ITenantsDb db) : IRequestHandler<DeactivateLocationCommand>
{
    public async Task Handle(DeactivateLocationCommand request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        var location = await db.FindLocationAsync(request.TenantId, request.LocationId, cancellationToken).ConfigureAwait(false);
        location.Deactivate();
        await db.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
    }
}

public sealed record AddSpaceCommand(
    Guid TenantId, Guid LocationId, string Name, SpaceType Type, int Capacity, decimal HourlyRate, SpaceAttributes Attributes) : IRequest<Space>;

public sealed class AddSpaceHandler(ITenantsDb db) : IRequestHandler<AddSpaceCommand, Space>
{
    public async Task<Space> Handle(AddSpaceCommand request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        var tenant = await db.FindTenantAsync(request.TenantId, cancellationToken).ConfigureAwait(false);
        var space = tenant.AddSpace(new LocationId(request.LocationId), request.Name, request.Type, request.Capacity, request.HourlyRate, request.Attributes);
        await db.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
        return space;
    }
}

public sealed record ListSpacesQuery(Guid TenantId, SpaceType? Type, int? MinCapacity, bool IncludeInactive, int Page, int PageSize) : IRequest<PagedItems<Space>>;

public sealed class ListSpacesHandler(ITenantsDb db) : IRequestHandler<ListSpacesQuery, PagedItems<Space>>
{
    public async Task<PagedItems<Space>> Handle(ListSpacesQuery request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        await db.EnsureTenantAsync(request.TenantId, cancellationToken).ConfigureAwait(false);
        var query = db.Spaces.AsNoTracking().Where(sp => (request.Type == null || sp.Type == request.Type)
            && (request.MinCapacity == null || sp.Capacity >= request.MinCapacity)
            && (request.IncludeInactive || sp.Status != SpaceStatus.Inactive));
        var total = await query.CountAsync(cancellationToken).ConfigureAwait(false);
        var items = await query.OrderBy(sp => sp.Name).ThenBy(sp => sp.Id).Skip((request.Page - 1) * request.PageSize).Take(request.PageSize).ToListAsync(cancellationToken).ConfigureAwait(false);
        return new PagedItems<Space>(items, total);
    }
}

public sealed record GetSpaceQuery(Guid TenantId, Guid SpaceId) : IRequest<Space>;

public sealed class GetSpaceHandler(ITenantsDb db) : IRequestHandler<GetSpaceQuery, Space>
{
    public async Task<Space> Handle(GetSpaceQuery request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        return await db.FindSpaceAsync(request.TenantId, request.SpaceId, cancellationToken).ConfigureAwait(false);
    }
}

public sealed record UpdateSpaceCommand(Guid TenantId, Guid SpaceId, string Name, int Capacity, decimal HourlyRate, SpaceAttributes Attributes) : IRequest<Space>;

public sealed class UpdateSpaceHandler(ITenantsDb db, IPublisher events) : IRequestHandler<UpdateSpaceCommand, Space>
{
    public async Task<Space> Handle(UpdateSpaceCommand request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        var space = await db.FindSpaceAsync(request.TenantId, request.SpaceId, cancellationToken).ConfigureAwait(false);
        space.Update(request.Name, request.Capacity, request.HourlyRate, request.Attributes);
        await db.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
        await events.Publish(new SpaceChanged(request.TenantId, request.SpaceId), cancellationToken).ConfigureAwait(false);
        return space;
    }
}

public sealed record DeactivateSpaceCommand(Guid TenantId, Guid SpaceId) : IRequest;

public sealed class DeactivateSpaceHandler(ITenantsDb db, IPublisher events) : IRequestHandler<DeactivateSpaceCommand>
{
    public async Task Handle(DeactivateSpaceCommand request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        var space = await db.FindSpaceAsync(request.TenantId, request.SpaceId, cancellationToken).ConfigureAwait(false);
        space.Deactivate();
        await db.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
        await events.Publish(new SpaceChanged(request.TenantId, request.SpaceId), cancellationToken).ConfigureAwait(false);
    }
}

/// <summary>UC-211: puts a space into maintenance (<c>Start</c> true) or back in service (BR-07). / UC-211: pone un espacio en mantenimiento (<c>Start</c> true) o lo devuelve al servicio (BR-07).</summary>
public sealed record SetSpaceMaintenanceCommand(Guid TenantId, Guid SpaceId, bool Start) : IRequest<Space>;

public sealed class SetSpaceMaintenanceHandler(ITenantsDb db, IPublisher events) : IRequestHandler<SetSpaceMaintenanceCommand, Space>
{
    public async Task<Space> Handle(SetSpaceMaintenanceCommand request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        var space = await db.FindSpaceAsync(request.TenantId, request.SpaceId, cancellationToken).ConfigureAwait(false);
        if (request.Start)
        {
            space.StartMaintenance();
        }
        else
        {
            space.EndMaintenance();
        }

        await db.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
        await events.Publish(new SpaceMaintenanceChanged(request.TenantId, request.SpaceId, request.Start), cancellationToken).ConfigureAwait(false);
        await events.Publish(new SpaceChanged(request.TenantId, request.SpaceId), cancellationToken).ConfigureAwait(false);
        return space;
    }
}

public sealed record GetCancellationPolicyQuery(Guid TenantId) : IRequest<CancellationPolicy>;

public sealed class GetCancellationPolicyHandler(ITenantsDb db) : IRequestHandler<GetCancellationPolicyQuery, CancellationPolicy>
{
    public async Task<CancellationPolicy> Handle(GetCancellationPolicyQuery request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        return (await db.FindTenantAsync(request.TenantId, cancellationToken).ConfigureAwait(false)).CancellationPolicy;
    }
}

public sealed record SetCancellationPolicyCommand(Guid TenantId, decimal FullRefundBeyondHours, decimal PartialRefundFromHours, decimal PartialRate) : IRequest<CancellationPolicy>;

public sealed class SetCancellationPolicyHandler(ITenantsDb db) : IRequestHandler<SetCancellationPolicyCommand, CancellationPolicy>
{
    public async Task<CancellationPolicy> Handle(SetCancellationPolicyCommand request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        if (request.FullRefundBeyondHours <= request.PartialRefundFromHours)
        {
            throw new RequestValidationException("FullRefundBeyondHours must be greater than PartialRefundFromHours.");
        }

        var policy = new CancellationPolicy(
            TimeSpan.FromHours((double)request.FullRefundBeyondHours), TimeSpan.FromHours((double)request.PartialRefundFromHours), request.PartialRate);
        var tenant = await db.FindTenantAsync(request.TenantId, cancellationToken).ConfigureAwait(false);
        tenant.ChangeCancellationPolicy(policy);
        await db.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
        return policy;
    }
}

public sealed record AddPlanCommand(
    Guid TenantId, string Name, decimal MonthlyPrice, decimal IncludedRoomHours, decimal DiscountRate, decimal? FreeCancellationHours) : IRequest<Plan>;

public sealed class AddPlanHandler(ITenantsDb db) : IRequestHandler<AddPlanCommand, Plan>
{
    public async Task<Plan> Handle(AddPlanCommand request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        if (request.IncludedRoomHours % 0.5m != 0)
        {
            throw new RequestValidationException("IncludedRoomHours must be a multiple of 0.5.");
        }

        var tenant = await db.FindTenantAsync(request.TenantId, cancellationToken).ConfigureAwait(false);
        var plan = tenant.AddPlan(request.Name, request.MonthlyPrice, request.IncludedRoomHours, request.DiscountRate, request.FreeCancellationHours);
        await db.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
        return plan;
    }
}

public sealed record ListPlansQuery(Guid TenantId) : IRequest<IReadOnlyList<Plan>>;

public sealed class ListPlansHandler(ITenantsDb db) : IRequestHandler<ListPlansQuery, IReadOnlyList<Plan>>
{
    public async Task<IReadOnlyList<Plan>> Handle(ListPlansQuery request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        return [.. (await db.FindTenantAsync(request.TenantId, cancellationToken).ConfigureAwait(false)).Plans];
    }
}

public sealed record AddPromoCodeCommand(Guid TenantId, string Code, decimal DiscountRate, DateTimeOffset ValidFrom, DateTimeOffset ValidUntil, int MaxUses) : IRequest<PromoCode>;

public sealed class AddPromoCodeHandler(ITenantsDb db) : IRequestHandler<AddPromoCodeCommand, PromoCode>
{
    public async Task<PromoCode> Handle(AddPromoCodeCommand request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        if (request.ValidUntil <= request.ValidFrom)
        {
            throw new RequestValidationException("ValidUntil must be after ValidFrom.");
        }

        var tenant = await db.FindTenantAsync(request.TenantId, cancellationToken).ConfigureAwait(false);
        if (tenant.FindPromoCode(request.Code) is not null)
        {
            throw new ConflictException($"The promo code {request.Code.Trim().ToUpperInvariant()} already exists.");
        }

        var promo = tenant.AddPromoCode(request.Code, request.DiscountRate, request.ValidFrom, request.ValidUntil, request.MaxUses);
        await db.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
        return promo;
    }
}

public sealed record AddMemberCommand(Guid TenantId, string Name, string Email, Guid? PlanId) : IRequest<Member>;

public sealed class AddMemberHandler(ITenantsDb db) : IRequestHandler<AddMemberCommand, Member>
{
    public async Task<Member> Handle(AddMemberCommand request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        var tenant = await db.FindTenantAsync(request.TenantId, cancellationToken).ConfigureAwait(false);
        PlanId? planId = request.PlanId is { } p ? tenant.GetPlan(new PlanId(p)).Id : null;
        var member = new Member(MemberId.New(), tenant.Id, request.Name, request.Email, planId: planId);
        db.Members.Add(member);
        await db.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
        return member;
    }
}

public sealed record UnblockMemberCommand(Guid TenantId, Guid MemberId, string Reason) : IRequest<Member>;

public sealed class UnblockMemberHandler(ITenantsDb db, TimeProvider clock) : IRequestHandler<UnblockMemberCommand, Member>
{
    public async Task<Member> Handle(UnblockMemberCommand request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        await db.EnsureTenantAsync(request.TenantId, cancellationToken).ConfigureAwait(false);
        var member = await db.FindMemberAsync(request.MemberId, cancellationToken).ConfigureAwait(false);
        member.Unblock(request.Reason, clock.GetUtcNow());
        await db.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
        return member;
    }
}

/// <summary>One line per tenant for the platform operator: no bookings, no members' names, only counts. / Una línea por tenant para el operador de plataforma: sin reservas ni nombres de miembros, solo conteos.</summary>
public sealed record TenantSummary(Guid Id, string Name, TenantStatus Status, Currency Currency, int Locations, int Spaces, int Members);

public sealed record ListTenantsQuery(int Page, int PageSize) : IRequest<(IReadOnlyList<TenantSummary> Items, int Total)>;

/// <summary>
/// The platform operator's read-only view across tenants (BR-63, UC-228). It is the one tenant query that crosses tenants on purpose,
/// so it marks the context with UseCrossTenant (the row-level policy of the database lets it through, ADR-033) and returns counts only.
/// Vista de solo lectura del operador de plataforma entre tenants (BR-63, UC-228). Es la única consulta de tenant que cruza tenants a propósito,
/// así que marca el contexto con UseCrossTenant (la política por fila de la base la deja pasar, ADR-033) y devuelve solo conteos.
/// </summary>
public sealed class ListTenantsHandler(ITenantsDb db) : IRequestHandler<ListTenantsQuery, (IReadOnlyList<TenantSummary> Items, int Total)>
{
    public async Task<(IReadOnlyList<TenantSummary> Items, int Total)> Handle(ListTenantsQuery request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        db.UseCrossTenant();
        var all = db.Tenants.IgnoreQueryFilters();
        var total = await all.CountAsync(cancellationToken).ConfigureAwait(false);
        var items = await all
            .OrderBy(t => t.Name).ThenBy(t => t.Id)
            .Skip((request.Page - 1) * request.PageSize).Take(request.PageSize)
            .Select(t => new TenantSummary(
                t.Id.Value, t.Name, t.Status, t.Currency,
                t.Locations.Count, t.Spaces.Count,
                db.Members.IgnoreQueryFilters().Count(m => m.TenantId == t.Id)))
            .ToListAsync(cancellationToken).ConfigureAwait(false);
        return (items, total);
    }
}
