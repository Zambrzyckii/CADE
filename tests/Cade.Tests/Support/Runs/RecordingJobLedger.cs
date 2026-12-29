using Cade.Application.Night;
using Cade.Application.Ports.Night;
using Cade.Domain.Jobs;
using Cade.Domain.Repositories;

namespace Cade.Tests.Support.Runs;

internal sealed class RecordingJobLedger(Action onRunStart) : IJobLedger
{
    private readonly List<decimal> _startedBudgets = [];
    private readonly List<(decimal BudgetUsd, decimal CostUsd)> _costs = [];

    public IReadOnlyList<decimal> StartedBudgets => _startedBudgets;

    public IReadOnlyList<(decimal BudgetUsd, decimal CostUsd)> Costs => _costs;

    public Task RecordRunStartAsync(JobKey job, decimal budgetUsd, CancellationToken ct)
    {
        _startedBudgets.Add(budgetUsd);
        onRunStart();
        return Task.CompletedTask;
    }

    public Task RecordRunCostAsync(JobKey job, decimal budgetUsd, decimal costUsd, CancellationToken ct)
    {
        _costs.Add((budgetUsd, costUsd));
        return Task.CompletedTask;
    }

    public Task<IReadOnlyList<InterruptedJob>> EndInterruptedAsync(string reason, CancellationToken ct) => throw Unsupported();

    public Task<JobKey?> OpenAsync(RepositoryId repository, NightWindow window, CancellationToken ct) => throw Unsupported();

    public Task RecordGateAsync(JobKey job, SelfStartResult gate, CancellationToken ct) => throw Unsupported();

    public Task RecordProgressAsync(JobKey job, JobProgress progress, int? findingsWaiting, CancellationToken ct) =>
        throw Unsupported();

    public Task<NightTotals> NightTotalsAsync(DateOnly night, CancellationToken ct) => throw Unsupported();

    public Task FinishAsync(JobKey job, JobOutcome outcome, string? reason, CancellationToken ct) => throw Unsupported();

    private static NotSupportedException Unsupported() => new("A recording job ledger records only the runs of a job.");
}
