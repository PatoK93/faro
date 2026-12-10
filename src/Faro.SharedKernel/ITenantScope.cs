namespace Faro.SharedKernel;

/// <summary>
/// Scopes the unit of work to one tenant (UC-31). Every module's database port extends it, so any handler can set the tenant
/// without knowing the concrete DbContext.
/// Acota la unidad de trabajo a un tenant (UC-31). El puerto de base de datos de cada módulo lo extiende, así cualquier
/// manejador fija el tenant sin conocer el DbContext concreto.
/// </summary>
public interface ITenantScope
{
    TenantId CurrentTenant { get; }

    void UseTenant(Guid tenantId);
}
