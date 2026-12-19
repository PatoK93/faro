using System.Collections.Concurrent;
using System.Reflection;
using Microsoft.Extensions.DependencyInjection;

namespace Faro.Mediation;

/// <summary>
/// The mediator: looks the handler up in the container of the current scope. Handler types are found once, at start, by scanning assemblies.
/// El mediador: busca el manejador en el contenedor del scope actual. Los tipos de manejador se buscan una vez, al arrancar, escaneando ensamblados.
/// </summary>
#pragma warning disable CA1812 // Created by the container. / Lo crea el contenedor.
internal sealed class Mediator(IServiceProvider services) : IMediator
{
    // Response-returning requests: one closed generic invoker per request type, built once. / Solicitudes con respuesta: un invocador genérico cerrado por tipo de solicitud, armado una vez.
    private static readonly ConcurrentDictionary<Type, Func<IServiceProvider, object, CancellationToken, object>> Invokers = new();

    public Task<TResponse> Send<TResponse>(IRequest<TResponse> request, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(request);
        var invoker = Invokers.GetOrAdd(request.GetType(), static type => BuildInvoker(type, typeof(TResponse)));
        return (Task<TResponse>)invoker(services, request, cancellationToken);
    }

    public Task Send<TRequest>(TRequest request, CancellationToken cancellationToken = default)
        where TRequest : IRequest
    {
        ArgumentNullException.ThrowIfNull(request);
        return services.GetRequiredService<IRequestHandler<TRequest>>().Handle(request, cancellationToken);
    }

    public async Task Publish<TNotification>(TNotification notification, CancellationToken cancellationToken = default)
        where TNotification : INotification
    {
        ArgumentNullException.ThrowIfNull(notification);
        // The listeners are looked up by the RUNTIME type: code that holds an INotification (a dispatcher that maps events) still reaches them. / Los oyentes se buscan por el tipo EN EJECUCIÓN: el código que tiene un INotification (un despachador que mapea eventos) igual los alcanza.
        var listenerType = typeof(INotificationHandler<>).MakeGenericType(notification.GetType());
        var handle = Listeners.GetOrAdd(listenerType, static type => type.GetMethod(nameof(INotificationHandler<INotification>.Handle))!);
        // One after another, in registration order, like MediatR's default; the first failure stops the rest. / De a uno, en orden de registro, como el valor por defecto de MediatR; la primera falla corta el resto.
        foreach (var listener in services.GetServices(listenerType))
        {
            await ((Task)handle.Invoke(listener, BindingFlags.DoNotWrapExceptions, null, [notification, cancellationToken], null)!).ConfigureAwait(false);
        }
    }

    private static readonly ConcurrentDictionary<Type, MethodInfo> Listeners = new();

    private static Func<IServiceProvider, object, CancellationToken, object> BuildInvoker(Type requestType, Type responseType)
    {
        var handlerType = typeof(IRequestHandler<,>).MakeGenericType(requestType, responseType);
        var handle = handlerType.GetMethod(nameof(IRequestHandler<IRequest<int>, int>.Handle))!;
        // DoNotWrapExceptions: a handler that throws before its first await surfaces its own exception, not a TargetInvocationException. / DoNotWrapExceptions: un manejador que lanza antes de su primer await muestra su propia excepción, no una TargetInvocationException.
        return (sp, request, ct) => handle.Invoke(sp.GetRequiredService(handlerType), BindingFlags.DoNotWrapExceptions, null, [request, ct], null)!;
    }
}

#pragma warning restore CA1812

/// <summary>Registration. / Registro.</summary>
public static class MediatorRegistration
{
    /// <summary>
    /// Registers the mediator and every handler and listener found in the given assemblies (public or internal classes, scoped).
    /// Registra el mediador y todo manejador y oyente hallado en los ensamblados dados (clases públicas o internas, scoped).
    /// </summary>
    public static IServiceCollection AddFaroMediator(this IServiceCollection services, params Assembly[] assemblies)
    {
        ArgumentNullException.ThrowIfNull(services);
        ArgumentNullException.ThrowIfNull(assemblies);
        services.AddScoped<Mediator>();
        services.AddScoped<IMediator>(sp => sp.GetRequiredService<Mediator>());
        services.AddScoped<ISender>(sp => sp.GetRequiredService<Mediator>());
        services.AddScoped<IPublisher>(sp => sp.GetRequiredService<Mediator>());

        foreach (var type in assemblies.SelectMany(a => a.GetTypes()).Where(t => t is { IsClass: true, IsAbstract: false, IsGenericTypeDefinition: false }).OrderBy(t => t.FullName, StringComparer.Ordinal))
        {
            foreach (var contract in type.GetInterfaces().Where(i => i.IsGenericType))
            {
                var definition = contract.GetGenericTypeDefinition();
                if (definition == typeof(IRequestHandler<,>) || definition == typeof(IRequestHandler<>) || definition == typeof(INotificationHandler<>))
                {
                    services.AddScoped(contract, type);
                }
            }
        }

        return services;
    }
}
