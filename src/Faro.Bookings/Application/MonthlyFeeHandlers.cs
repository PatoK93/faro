using System.Globalization;
using System.Security.Cryptography;
using System.Text;
using Faro.Billing.Contracts;
using Faro.Messaging;
using MediatR;
using Microsoft.EntityFrameworkCore;

namespace Faro.Bookings.Application;

/// <summary>
/// UC-214 (BR-58): asks Billing for the monthly plan fee of every member of an active tenant whose plan has a price, for one period ("yyyy-MM", UTC). Across ALL tenants, like the
/// overdue sweep, so it opts out of the tenant filter on purpose. Idempotent: the idempotency key comes from tenant, member and period, and Billing keeps one invoice per
/// (tenant, member, period), so running it twice charges once. Bookings pay their own hours (BR-23), so an overage is never billed again here.
/// UC-214 (BR-58): pide a Facturación la cuota mensual del plan de cada miembro de un tenant activo cuyo plan tiene precio, para un período («yyyy-MM», UTC). En TODOS los tenants,
/// como el barrido de vencidas, así que se salta el filtro de tenant a propósito. Idempotente: la clave de idempotencia sale de tenant, miembro y período, y Facturación guarda una
/// factura por (tenant, miembro, período), así correrlo dos veces cobra una. Las reservas pagan sus propias horas (BR-23), por lo que un excedente nunca se factura de nuevo acá.
/// </summary>
public sealed record IssueMonthlyFeesCommand(string Period) : IRequest<MonthlyFeesResult>;

public sealed record MonthlyFeesResult(string Period, int Requested);

public sealed class IssueMonthlyFeesHandler(IBookingsDb db, TimeProvider clock) : IRequestHandler<IssueMonthlyFeesCommand, MonthlyFeesResult>
{
    /// <summary>The period of an instant: its UTC month as "yyyy-MM". / El período de un instante: su mes UTC como «yyyy-MM».</summary>
    public static string PeriodOf(DateTimeOffset instant) => instant.UtcDateTime.ToString("yyyy-MM", CultureInfo.InvariantCulture);

    /// <summary>Same tenant, member and period always give the same key (BR-54). / El mismo tenant, miembro y período dan siempre la misma clave (BR-54).</summary>
    public static Guid PaymentKeyOf(Guid tenantId, Guid memberId, string period) =>
        new(SHA256.HashData(Encoding.UTF8.GetBytes($"monthly-fee:{tenantId:N}:{memberId:N}:{period}"))[..16]);

    public async Task<MonthlyFeesResult> Handle(IssueMonthlyFeesCommand request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        if (!DateTime.TryParseExact(request.Period, "yyyy-MM", CultureInfo.InvariantCulture, DateTimeStyles.None, out _))
        {
            throw new RequestValidationException("Period must look like 2026-12.");
        }

        var tenants = await db.Tenants.IgnoreQueryFilters().Include(t => t.Plans).Where(t => t.Status == TenantStatus.Active).ToListAsync(cancellationToken).ConfigureAwait(false);
        var members = await db.Members.IgnoreQueryFilters().Where(m => m.PlanId != null).ToListAsync(cancellationToken).ConfigureAwait(false);
        var requested = 0;
        foreach (var tenant in tenants)
        {
            foreach (var member in members.Where(m => m.TenantId == tenant.Id))
            {
                var plan = tenant.Plans.FirstOrDefault(p => p.Id == member.PlanId);
                if (plan is null || plan.MonthlyPrice <= 0m)
                {
                    continue;
                }

                var net = plan.MonthlyPrice;
                var vat = Math.Round(net * tenant.VatRate, 2, MidpointRounding.ToEven);
                Outbox.Enqueue(
                    db,
                    Queues.BillingCommands,
                    new ChargeMonthlyFeeRequested(tenant.Id.Value, member.Id.Value, plan.Id.Value, request.Period, net, vat, net + vat, tenant.Currency.ToString(), PaymentKeyOf(tenant.Id.Value, member.Id.Value, request.Period)),
                    tenant.Id.Value,
                    clock);
                requested++;
            }
        }

        if (requested > 0)
        {
            await db.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
        }

        return new MonthlyFeesResult(request.Period, requested);
    }
}
