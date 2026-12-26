using Cade.Application.Night;
using Cade.Domain.Jobs;
using Cade.Domain.Repositories;

namespace Cade.Application.Ports.Night;

// Every member that takes a job throws InvalidOperationException when the job already has an outcome.
public interface IJobLedger
{
    // Call it only when no run is in progress.
    Task<IReadOnlyList<InterruptedJob>> EndInterruptedAsync(string reason, CancellationToken ct);

    // Null when the repository already has a job for the night, which stays as it is.
    Task<JobKey?> OpenAsync(RepositoryId repository, NightWindow window, CancellationToken ct);

    Task RecordGateAsync(JobKey job, SelfStartResult gate, CancellationToken ct);

    // Keeps the stored number of waiting findings when findingsWaiting is null.
    Task RecordProgressAsync(JobKey job, JobProgress progress, int? findingsWaiting, CancellationToken ct);

    Task RecordRunStartAsync(JobKey job, decimal budgetUsd, CancellationToken ct);

    // budgetUsd must be the amount that RecordRunStartAsync added for the run.
    Task RecordRunCostAsync(JobKey job, decimal budgetUsd, decimal costUsd, CancellationToken ct);

    Task<NightTotals> NightTotalsAsync(DateOnly night, CancellationToken ct);

    Task FinishAsync(JobKey job, JobOutcome outcome, string? reason, CancellationToken ct);
}
