namespace Faro.SharedKernel;

/// <summary>
/// Marker of a domain event: something that happened inside an aggregate, raised by the aggregate itself (step 8, gaps; ADR-035).
/// It never leaves the module: the application layer turns it into an integration event of the module's contract.
/// Marca de un evento de dominio: algo que pasó dentro de un agregado, levantado por el propio agregado (paso 8, gaps; ADR-035).
/// Nunca sale del módulo: la capa de aplicación lo convierte en un evento de integración del contrato del módulo.
/// </summary>
#pragma warning disable CA1040 // Marker interface on purpose. / Interfaz marcadora a propósito.
public interface IDomainEvent;
#pragma warning restore CA1040
