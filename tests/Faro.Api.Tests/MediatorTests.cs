using Faro.Mediation;
using Microsoft.Extensions.DependencyInjection;
using Shouldly;

namespace Faro.Api.Tests;

// ADR-034: Faro's own mediator keeps MediatR's behaviour for what Faro uses (UC-225). / El mediador propio mantiene el comportamiento de MediatR en lo que Faro usa (UC-225).
public sealed class MediatorTests
{
    private sealed record Add(int A, int B) : IRequest<int>;

    private sealed record Ping : IRequest;

    private sealed record Happened(string Name) : INotification;

    private sealed class AddHandler : IRequestHandler<Add, int>
    {
        public Task<int> Handle(Add request, CancellationToken cancellationToken) => Task.FromResult(request.A + request.B);
    }

    private sealed class PingHandler(Log log) : IRequestHandler<Ping>
    {
        public Task Handle(Ping request, CancellationToken cancellationToken)
        {
            log.Lines.Add("ping");
            return Task.CompletedTask;
        }
    }

    private sealed class FirstListener(Log log) : INotificationHandler<Happened>
    {
        public Task Handle(Happened notification, CancellationToken cancellationToken)
        {
            log.Lines.Add("first " + notification.Name);
            return Task.CompletedTask;
        }
    }

    private sealed class SecondListener(Log log) : INotificationHandler<Happened>
    {
        public Task Handle(Happened notification, CancellationToken cancellationToken)
        {
            log.Lines.Add("second " + notification.Name);
            return Task.CompletedTask;
        }
    }

    private sealed class Log
    {
        public List<string> Lines { get; } = [];
    }

    private static ServiceProvider Build(out Log log)
    {
        log = new Log();
        var shared = log;
        var services = new ServiceCollection();
        services.AddSingleton(shared);
        services.AddFaroMediator(typeof(MediatorTests).Assembly);
        return services.BuildServiceProvider();
    }

    [Fact]
    public async Task Send_returns_what_the_single_handler_returns()
    {
        using var provider = Build(out _);
        using var scope = provider.CreateScope();

        var result = await scope.ServiceProvider.GetRequiredService<ISender>().Send(new Add(2, 3));

        result.ShouldBe(5);
    }

    [Fact]
    public async Task Send_of_a_request_with_no_result_runs_its_handler()
    {
        using var provider = Build(out var log);
        using var scope = provider.CreateScope();

        await scope.ServiceProvider.GetRequiredService<ISender>().Send(new Ping());

        log.Lines.ShouldBe(["ping"]);
    }

    [Fact]
    public async Task Publish_reaches_every_listener_one_after_another_in_a_fixed_order()
    {
        using var provider = Build(out var log);
        using var scope = provider.CreateScope();

        await scope.ServiceProvider.GetRequiredService<IPublisher>().Publish(new Happened("x"));

        log.Lines.ShouldBe(["first x", "second x"]);
    }

    [Fact]
    public async Task Publish_reaches_the_listeners_of_the_runtime_type_even_when_the_variable_is_typed_as_the_interface()
    {
        using var provider = Build(out var log);
        using var scope = provider.CreateScope();
        INotification held = new Happened("y");

        await scope.ServiceProvider.GetRequiredService<IPublisher>().Publish(held);

        log.Lines.ShouldBe(["first y", "second y"]);
    }

    [Fact]
    public async Task Publish_with_no_listener_does_nothing()
    {
        using var provider = Build(out _);
        using var scope = provider.CreateScope();

        await scope.ServiceProvider.GetRequiredService<IPublisher>().Publish(new Unheard());
    }

    [Fact]
    public async Task Send_without_a_handler_fails_loudly()
    {
        using var provider = Build(out _);
        using var scope = provider.CreateScope();

        await Should.ThrowAsync<InvalidOperationException>(() => scope.ServiceProvider.GetRequiredService<ISender>().Send(new NoHandler()));
    }

    [Fact]
    public async Task A_failing_listener_stops_the_ones_after_it()
    {
        using var provider = Build(out var log);
        using var scope = provider.CreateScope();

        await Should.ThrowAsync<InvalidOperationException>(() => scope.ServiceProvider.GetRequiredService<IPublisher>().Publish(new Explodes()));

        log.Lines.ShouldBeEmpty();
    }

    private sealed record Unheard : INotification;

    private sealed record NoHandler : IRequest<int>;

    private sealed record Explodes : INotification;

    private sealed class ExplodingListener : INotificationHandler<Explodes>
    {
        public Task Handle(Explodes notification, CancellationToken cancellationToken) => throw new InvalidOperationException("boom");
    }

    private sealed class ThenListener(Log log) : INotificationHandler<Explodes>
    {
        public Task Handle(Explodes notification, CancellationToken cancellationToken)
        {
            log.Lines.Add("after");
            return Task.CompletedTask;
        }
    }
}
