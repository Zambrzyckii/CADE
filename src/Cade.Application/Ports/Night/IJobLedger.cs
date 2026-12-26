using Cade.Application.Night;
using Cade.Domain.Jobs;
using Cade.Domain.Repositories;

namespace Cade.Application.Ports.Night;

/// <summary>Every member that takes a job throws InvalidOperationException when the job already has an outcome.</summary>
public interface IJobLedger
{
    /// <summary>Call it only when no run is in progress.</summary>
    Task<IReadOnlyList<InterruptedJob>> EndInterruptedAsync(string reason, CancellationToken ct);

    /// <summary>Null when the repository already has a job for the night, which stays as it is.</summary>
    Task<JobKey?> OpenAsync(RepositoryId repository, NightWindow window, CancellationToken ct);

    Task RecordGateAsync(JobKey job, SelfStartResult gate, CancellationToken ct);

    /// <summary>Keeps the stored number of waiting findings when findingsWaiting is null.</summary>
    Task RecordProgressAsync(JobKey job, JobProgress progress, int? findingsWaiting, CancellationToken ct);

    Task RecordRunStartAsync(JobKey job, decimal budgetUsd, CancellationToken ct);

    /// <summary>budgetUsd must be the amount that <see cref="RecordRunStartAsync"/> added for the run.</summary>
    Task RecordRunCostAsync(JobKey job, decimal budgetUsd, decimal costUsd, CancellationToken ct);

    Task<NightTotals> NightTotalsAsync(DateOnly night, CancellationToken ct);

    Task FinishAsync(JobKey job, JobOutcome outcome, string? reason, CancellationToken ct);
}
