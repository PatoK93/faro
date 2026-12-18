using System.Diagnostics.Metrics;
using System.Reflection;
using Faro.Api.Services;
using Faro.SharedKernel;
using Hangfire;
using Hangfire.Common;
using Hangfire.States;
using Shouldly;

namespace Faro.Api.Tests;

/// <summary>
/// TD-68, UC-204: a background job that failed for good is counted (<c>faro.jobs.failed</c>, by job type) so an alert can fire; a retry or a success is not counted.
/// TD-68, UC-204: un trabajo en segundo plano que falló definitivamente se cuenta (<c>faro.jobs.failed</c>, por tipo) para que una alerta pueda avisar; un reintento o un éxito no se cuentan.
/// </summary>
public sealed class JobFailureMetricTests
{
    [Fact]
    public void A_failed_state_is_counted_by_job_type_and_other_states_are_not()
    {
        var counted = new List<string>();
        using var listener = new MeterListener();
        listener.InstrumentPublished = (instrument, l) =>
        {
            if (instrument.Meter.Name == FaroTelemetry.SourceName && instrument.Name == "faro.jobs.failed")
            {
                l.EnableMeasurementEvents(instrument);
            }
        };
        listener.SetMeasurementEventCallback<long>((_, value, tags, _) => counted.Add($"{value}:{tags[0].Value}"));
        listener.Start();
        var filter = new JobFailureMetricFilter();
        var job = new BackgroundJob("1", Job.FromExpression<OverdueSweepJob>(j => j.RunAsync(CancellationToken.None)), DateTime.UtcNow);

        filter.OnStateApplied(Context(job, new FailedState(new InvalidOperationException("boom"))), null!);
        filter.OnStateApplied(Context(job, new ScheduledState(TimeSpan.FromSeconds(30))), null!); // a retry / un reintento
        filter.OnStateApplied(Context(job, new SucceededState(null, 1, 1)), null!);

        counted.ShouldBe([$"1:{nameof(OverdueSweepJob)}"]);
    }

    private static ApplyStateContext Context(BackgroundJob job, IState state) =>
        (ApplyStateContext)typeof(ApplyStateContext).GetConstructors(BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic)
            .First(c => c.GetParameters().Length == 6)
            .Invoke([new NoStorage(), Inert<Hangfire.Storage.IStorageConnection>(), Inert<Hangfire.Storage.IWriteOnlyTransaction>(), job, state, "Processing"]);

    private static T Inert<T>() where T : class => DispatchProxy.Create<T, InertProxy>();

    /// <summary>Answers every call with the default value: the filter under test never touches storage. / Responde toda llamada con el valor por defecto: el filtro probado nunca toca el almacenamiento.</summary>
#pragma warning disable CA1852, CA1812 // DispatchProxy needs an unsealed proxy type that nothing else uses by name. / DispatchProxy necesita un tipo de proxy sin sellar.
    private class InertProxy : DispatchProxy
    {
        protected override object? Invoke(MethodInfo? targetMethod, object?[]? args) => null;
    }

    private sealed class NoStorage : JobStorage
    {
        public override Hangfire.Storage.IMonitoringApi GetMonitoringApi() => throw new NotSupportedException();

        public override Hangfire.Storage.IStorageConnection GetConnection() => throw new NotSupportedException();
    }
}
