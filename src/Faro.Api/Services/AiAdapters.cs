using System.Globalization;
using System.Text;
using Faro.Ai;
using Faro.Bookings.Application;
using Faro.Tenants.Application;
using Faro.Tenants.Domain;
using Faro.Mediation;

namespace Faro.Api.Services;

/// <summary>
/// Builds the policy documents of a tenant from its own data (UC-122). Promo codes are described by rule, never by value: a member must not read a discount code through the assistant.
/// Arma los documentos de políticas de un tenant desde sus propios datos (UC-122). Los códigos promocionales se describen por regla, nunca por valor: un socio no debe leer un código de descuento por el asistente.
/// </summary>
internal sealed class TenantPolicySource(ITenantsDb db) : IPolicySource
{
    private static string F(FormattableString text) => text.ToString(CultureInfo.InvariantCulture);

    public async Task<IReadOnlyList<PolicyDocument>> GetDocumentsAsync(Guid tenantId, CancellationToken ct)
    {
        var tenant = await db.FindTenantAsync(tenantId, ct).ConfigureAwait(false);
        var docs = new List<PolicyDocument>();

        var cp = tenant.CancellationPolicy;
        docs.Add(new PolicyDocument("politica-cancelacion",
            F($"Cancelación de reservas en {tenant.Name}: se reembolsa el 100% si se cancela con más de {cp.FullRefundBeyond.TotalHours:0.##} horas de anticipación.\n")
            + F($"Entre {cp.PartialRefundFrom.TotalHours:0.##} y {cp.FullRefundBeyond.TotalHours:0.##} horas antes se reembolsa el {cp.PartialRate * 100:0.##}%.\n")
            + F($"Con menos de {cp.PartialRefundFrom.TotalHours:0.##} horas de anticipación no hay reembolso.")));

        docs.Add(new PolicyDocument("datos-generales",
            F($"{tenant.Name} cobra en {tenant.Currency.ToString().ToUpperInvariant()} con IVA del {tenant.VatRate * 100:0.##}%.\n")
            + F($"Entre una reserva y la siguiente hay {tenant.CleaningBuffer.TotalMinutes:0} minutos de limpieza.")));

        if (tenant.Plans.Count > 0)
        {
            docs.Add(new PolicyDocument("planes", string.Join('\n', tenant.Plans.Select(p =>
                F($"Plan {p.Name}: {p.MonthlyPrice:0.##} por mes, {p.IncludedRoomHours:0.##} horas de sala incluidas, {p.DiscountRate * 100:0.##}% de descuento en reservas")
                + (p.FreeCancellationHours is { } h ? F($", cancelación gratis hasta {h:0.##} horas antes.") : ".")))));
        }

        if (tenant.PromoCodes.Count > 0)
        {
            docs.Add(new PolicyDocument("codigos-promocionales", string.Join('\n', tenant.PromoCodes.Select(c => F($"Hay un código promocional con {c.DiscountRate * 100:0.##}% de descuento, válido del {c.ValidFrom:yyyy-MM-dd} al {c.ValidUntil:yyyy-MM-dd} y hasta {c.MaxUses} usos. Pedí el código al operador."))
                .Prepend("Los códigos promocionales se aplican al reservar y no se acumulan con el descuento del plan (se aplica el mayor)."))));
        }

        foreach (var l in tenant.Locations.Where(l => l.Status == LocationStatus.Active))
        {
            var sb = new StringBuilder();
            sb.Append(F($"Sede {l.Name}, {l.Address}, zona horaria {l.TimeZone.Id}.\n"));
            foreach (var (day, hours) in l.OpeningHours.Days.OrderBy(d => (int)d.Key == 0 ? 7 : (int)d.Key))
            {
                sb.Append(F($"{day}: abre {hours.Open:HH\\:mm}, cierra {hours.Close:HH\\:mm}.\n"));
            }

            docs.Add(new PolicyDocument($"sede-{l.Name.ToUpperInvariant().Replace(' ', '-')}", sb.ToString()));
        }

        return docs;
    }
}

