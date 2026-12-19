namespace Faro.Mediation;

#pragma warning disable CA1040 // Marker interfaces on purpose: the request and notification types are found by them. / Interfaces marcadoras a propósito: los tipos de solicitud y notificación se reconocen por ellas.

// Faro's own mediator (step 8, gaps; ADR-034). Same shapes as MediatR 15 so handlers did not change: one request, one handler;
// a notification reaches every listener, in registration order.
// Mediador propio de Faro (paso 8, gaps; ADR-034). Mismas formas que MediatR 15 para que los manejadores no cambien: una
// solicitud, un manejador; una notificación llega a todos los oyentes, en orden de registro.

/// <summary>A request that returns <typeparamref name="TResponse"/>. / Una solicitud que devuelve <typeparamref name="TResponse"/>.</summary>
public interface IRequest<out TResponse>;

/// <summary>A request with no result. / Una solicitud sin resultado.</summary>
public interface IRequest;

/// <summary>Handles one request type. / Maneja un tipo de solicitud.</summary>
public interface IRequestHandler<in TRequest, TResponse>
    where TRequest : IRequest<TResponse>
{
    Task<TResponse> Handle(TRequest request, CancellationToken cancellationToken);
}

/// <summary>Handles a request with no result. / Maneja una solicitud sin resultado.</summary>
public interface IRequestHandler<in TRequest>
    where TRequest : IRequest
{
    Task Handle(TRequest request, CancellationToken cancellationToken);
}

/// <summary>Something that happened; any number of listeners. / Algo que pasó; cualquier cantidad de oyentes.</summary>
public interface INotification;

/// <summary>Listens to one notification type. / Escucha un tipo de notificación.</summary>
public interface INotificationHandler<in TNotification>
    where TNotification : INotification
{
    Task Handle(TNotification notification, CancellationToken cancellationToken);
}

/// <summary>Sends a request to its single handler. / Envía una solicitud a su único manejador.</summary>
public interface ISender
{
    Task<TResponse> Send<TResponse>(IRequest<TResponse> request, CancellationToken cancellationToken = default);

    Task Send<TRequest>(TRequest request, CancellationToken cancellationToken = default)
        where TRequest : IRequest;
}

/// <summary>Publishes a notification to every listener. / Publica una notificación a todos los oyentes.</summary>
public interface IPublisher
{
    Task Publish<TNotification>(TNotification notification, CancellationToken cancellationToken = default)
        where TNotification : INotification;
}

/// <summary>Both at once. / Ambos a la vez.</summary>
public interface IMediator : ISender, IPublisher;

#pragma warning restore CA1040
