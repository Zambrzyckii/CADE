using Cade.Application.Night;
using Cade.Domain.Jobs;
using Cade.Domain.Repositories;

namespace Cade.Application.Ports;

public interface IJobLedger
{
    /// <summary>
    /// Ends every job without an outcome as failed with the reason, whatever its night, and returns the jobs it ended.
    /// Call it only when no run is in progress.
    /// </summary>
    Task<IReadOnlyList<InterruptedJob>> EndInterruptedAsync(string reason, CancellationToken ct);

    /// <summary>Null when the repository already has a job for the night, which stays as it is.</summary>
    Task<JobKey?> OpenAsync(RepositoryId repository, NightWindow window, CancellationToken ct);

    Task RecordGateAsync(JobKey job, SelfStartResult gate, CancellationToken ct);

    /// <summary>Keeps the stored number of waiting findings when findingsWaiting is null.</summary>
    Task RecordProgressAsync(JobKey job, JobProgress progress, int? findingsWaiting, CancellationToken ct);

    /// <summary>Adds one started run and its whole budget to the cost of the job.</summary>
    Task RecordRunStartAsync(JobKey job, decimal budgetUsd, CancellationToken ct);

    /// <summary>Replaces the budget that <see cref="RecordRunStartAsync"/> added with the cost of the run.</summary>
    Task RecordRunCostAsync(JobKey job, decimal budgetUsd, decimal costUsd, CancellationToken ct);

    /// <summary>Sums over every job of the night, whatever its repository.</summary>
    Task<NightTotals> NightTotalsAsync(DateOnly night, CancellationToken ct);

    /// <summary>Keeps the progress. Throws InvalidOperationException when the job already has an outcome.</summary>
    Task FinishAsync(JobKey job, JobOutcome outcome, string? reason, CancellationToken ct);
}
