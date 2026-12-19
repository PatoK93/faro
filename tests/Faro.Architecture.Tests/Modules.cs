using System.Reflection;

namespace Faro.Architecture.Tests;

/// <summary>
/// The assemblies of the modular monolith and what each may reference (ADR-003). One place to read the dependency map.
/// Los ensamblados del monolito modular y qué puede referenciar cada uno (ADR-003). Un solo lugar para leer el mapa de dependencias.
/// </summary>
internal static class Modules
{
    public static readonly Assembly SharedKernel = typeof(Faro.SharedKernel.DomainException).Assembly;
    public static readonly Assembly Mediation = typeof(Faro.Mediation.IMediator).Assembly;
    public static readonly Assembly Tenants = typeof(Faro.Tenants.Domain.Tenant).Assembly;
    public static readonly Assembly Bookings = typeof(Faro.Bookings.Domain.Booking).Assembly;
    public static readonly Assembly BookingsContracts = typeof(Faro.Bookings.Contracts.BookingConfirmed).Assembly;
    public static readonly Assembly Messaging = typeof(Faro.Messaging.MessageEnvelope).Assembly;
    public static readonly Assembly BillingContracts = typeof(Faro.Billing.Contracts.Queues).Assembly;
    public static readonly Assembly Billing = typeof(Faro.Billing.Domain.Invoice).Assembly;
    public static readonly Assembly Notifications = typeof(Faro.Notifications.Domain.NotificationRecord).Assembly;
    public static readonly Assembly Api = Assembly.Load("Faro.Api");
    public static readonly Assembly BillingService = Assembly.Load("Faro.Billing.Service");

    /// <summary>Every production assembly. / Todos los ensamblados de producción.</summary>
    public static readonly Assembly[] All = [SharedKernel, Mediation, Messaging, Tenants, Bookings, BookingsContracts, BillingContracts, Billing, Notifications, Api, BillingService];

    /// <summary>
    /// For each module, the Faro assemblies it is allowed to reference (UC-53). Tenants is upstream of Bookings; Billing and
    /// Notifications see Bookings only through its contract; nobody references Billing or Notifications except the host.
    /// Para cada módulo, los ensamblados Faro que puede referenciar (UC-53). Tenants está aguas arriba de Reservas; Facturación y
    /// Notificaciones ven Reservas solo por su contrato; nadie referencia Facturación ni Notificaciones salvo el anfitrión.
    /// </summary>
    public static readonly IReadOnlyDictionary<Assembly, string[]> Allowed = new Dictionary<Assembly, string[]>
    {
        [SharedKernel] = [],
        [Mediation] = [],
        [Messaging] = ["Faro.SharedKernel"],
        [BillingContracts] = [],
        [Tenants] = ["Faro.SharedKernel", "Faro.Mediation"],
        [BookingsContracts] = ["Faro.Mediation"],
        [Bookings] = ["Faro.SharedKernel", "Faro.Mediation", "Faro.Tenants", "Faro.Bookings.Contracts", "Faro.Billing.Contracts", "Faro.Messaging"],
        [Billing] = ["Faro.SharedKernel", "Faro.Billing.Contracts", "Faro.Messaging"],
        [Notifications] = ["Faro.SharedKernel", "Faro.Mediation", "Faro.Bookings.Contracts"],
    };
}
