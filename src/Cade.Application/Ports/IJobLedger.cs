using Cade.Application.Night;
using Cade.Domain.Jobs;
using Cade.Domain.Repositories;

namespace Cade.Application.Ports;

public interface IJobLedger
{
    // Ends every job without an outcome as failed with the reason, whatever its night, and keeps the rest of its row.
    // Returns the jobs it ended. For the start of a tick, when no run is in progress.
    Task<IReadOnlyList<InterruptedJob>> EndInterruptedAsync(string reason, CancellationToken ct);

    // Inserts the job of the repository and the night with the window. Null when there is one already, which stays as it is.
    Task<JobKey?> OpenAsync(RepositoryId repository, NightWindow window, CancellationToken ct);

    Task RecordGateAsync(JobKey job, SelfStartResult gate, CancellationToken ct);

    // Keeps the stored number of waiting findings when findingsWaiting is null.
    Task RecordProgressAsync(JobKey job, JobProgress progress, int? findingsWaiting, CancellationToken ct);

    // Adds one started run and its whole budget to the job.
    Task RecordRunStartAsync(JobKey job, decimal budgetUsd, CancellationToken ct);

    // Replaces the budget that RecordRunStartAsync added with the cost of the run.
    Task RecordRunCostAsync(JobKey job, decimal budgetUsd, decimal costUsd, CancellationToken ct);

    // The runs started and their cost over every job of the night, whatever its repository.
    Task<NightTotals> NightTotalsAsync(DateOnly night, CancellationToken ct);

    // Writes the outcome, the reason and the end time, and keeps the progress.
    // Throws InvalidOperationException when the job already has an outcome.
    Task FinishAsync(JobKey job, JobOutcome outcome, string? reason, CancellationToken ct);
}
