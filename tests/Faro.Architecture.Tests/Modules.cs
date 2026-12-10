using System.Reflection;

namespace Faro.Architecture.Tests;

/// <summary>
/// The assemblies of the modular monolith and what each may reference (ADR-003). One place to read the dependency map.
/// Los ensamblados del monolito modular y qué puede referenciar cada uno (ADR-003). Un solo lugar para leer el mapa de dependencias.
/// </summary>
internal static class Modules
{
    public static readonly Assembly SharedKernel = typeof(Faro.SharedKernel.DomainException).Assembly;
    public static readonly Assembly Tenants = typeof(Faro.Tenants.Domain.Tenant).Assembly;
    public static readonly Assembly Bookings = typeof(Faro.Bookings.Domain.Booking).Assembly;
    public static readonly Assembly BookingsContracts = typeof(Faro.Bookings.Contracts.BookingConfirmed).Assembly;
    public static readonly Assembly Billing = typeof(Faro.Billing.Domain.Invoice).Assembly;
    public static readonly Assembly Notifications = typeof(Faro.Notifications.Domain.NotificationRecord).Assembly;
    public static readonly Assembly Api = Assembly.Load("Faro.Api");

    /// <summary>Every production assembly. / Todos los ensamblados de producción.</summary>
    public static readonly Assembly[] All = [SharedKernel, Tenants, Bookings, BookingsContracts, Billing, Notifications, Api];

    /// <summary>
    /// For each module, the Faro assemblies it is allowed to reference (UC-53). Tenants is upstream of Bookings; Billing and
    /// Notifications see Bookings only through its contract; nobody references Billing or Notifications except the host.
    /// Para cada módulo, los ensamblados Faro que puede referenciar (UC-53). Tenants está aguas arriba de Reservas; Facturación y
    /// Notificaciones ven Reservas solo por su contrato; nadie referencia Facturación ni Notificaciones salvo el anfitrión.
    /// </summary>
    public static readonly IReadOnlyDictionary<Assembly, string[]> Allowed = new Dictionary<Assembly, string[]>
    {
        [SharedKernel] = [],
        [Tenants] = ["Faro.SharedKernel"],
        [BookingsContracts] = [],
        [Bookings] = ["Faro.SharedKernel", "Faro.Tenants", "Faro.Bookings.Contracts"],
        [Billing] = ["Faro.SharedKernel", "Faro.Bookings.Contracts"],
        [Notifications] = ["Faro.SharedKernel", "Faro.Bookings.Contracts"],
    };
}
