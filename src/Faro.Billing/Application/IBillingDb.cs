using Microsoft.EntityFrameworkCore;

namespace Faro.Billing.Application;

/// <summary>Database port of the Billing module: only its own table. / Puerto de base de datos del módulo Facturación: solo su tabla.</summary>
public interface IBillingDb : ITenantScope
{
    DbSet<Invoice> Invoices { get; }

    Task<int> SaveChangesAsync(CancellationToken cancellationToken = default);
}
