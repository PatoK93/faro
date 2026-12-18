using Faro.SharedKernel;
using Hangfire.Common;
using Hangfire.States;

namespace Faro.Api.Services;

/// <summary>
/// Counts a background job that failed for good (TD-68, UC-204): <c>faro.jobs.failed</c>, tagged with the job type, feeds the alert "faro-job-failed". Hangfire turns a failure into a retry while attempts remain (<c>[AutomaticRetry]</c>),
/// so a <see cref="FailedState"/> that is applied means the retries are over.
/// Cuenta un trabajo en segundo plano que falló definitivamente (TD-68, UC-204): <c>faro.jobs.failed</c>, con el tipo de trabajo, alimenta la alerta «faro-job-failed». Hangfire convierte una falla en reintento mientras quedan intentos
/// (<c>[AutomaticRetry]</c>), así que un <see cref="FailedState"/> aplicado significa que los reintentos terminaron.
/// </summary>
internal sealed class JobFailureMetricFilter : JobFilterAttribute, IApplyStateFilter
{
    public void OnStateApplied(ApplyStateContext context, Hangfire.Storage.IWriteOnlyTransaction transaction)
    {
        ArgumentNullException.ThrowIfNull(context);
        if (context.NewState is FailedState)
        {
            FaroTelemetry.JobsFailed.Add(1, new KeyValuePair<string, object?>("job", context.BackgroundJob.Job?.Type.Name ?? "unknown"));
        }
    }

    public void OnStateUnapplied(ApplyStateContext context, Hangfire.Storage.IWriteOnlyTransaction transaction)
    {
    }
}
