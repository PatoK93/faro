using Microsoft.EntityFrameworkCore;

namespace Faro.Notifications.Application;

/// <summary>Database port of the Notifications module: only its own table. / Puerto de base de datos del módulo Notificaciones: solo su tabla.</summary>
public interface INotificationsDb : ITenantScope
{
    DbSet<NotificationRecord> Notifications { get; }

    Task<int> SaveChangesAsync(CancellationToken cancellationToken = default);
}
