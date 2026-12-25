using Cade.Application.Agents;
using Cade.Application.Ports;
using Cade.Application.Runs;
using Cade.Application.Runs.Kinds;
using Cade.Application.Tasks;
using Cade.Domain.Jobs;
using Cade.Domain.Runs;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace Cade.Application.Night;

/// <summary>Every run of a night starts here, so that the caps count what was started and not what was recorded.</summary>
public sealed class NightRuns(
    RunService runs, IEnumerable<RunKindDefinition> kinds, IOptionsMonitor<AgentProfileOptions> profiles, IJobLedger jobs,
    ISecretStore secrets, ILogger<NightRuns> logger)
{
    /// <summary>
    /// The job carries the whole budget before the run starts, and nothing runs when that write fails.
    /// A run that reports no cost stays at its budget, because it may have spent all of it.
    /// </summary>
    public async Task<RunServiceResult> RunAsync(JobKey job, RunRequest request, CancellationToken ct)
    {
        var definition = RunKindDefinition.For(kinds, request);
        var budget = profiles.Get(definition.OptionsName).MaxBudgetUsd;
        await jobs.RecordRunStartAsync(job, budget, ct);
        var ran = await runs.RunAsync(request, ct);
        if (CostOf(ran) is { } cost)
        {
            await TryRecordCostAsync(job, definition.Kind, budgetUsd: budget, costUsd: cost);
        }

        return ran;
    }

    /// <summary>
    /// A failure is only logged, because the caller still has to store what the run has paid for.
    /// The budget then stays on the job, which is never too little for the caps.
    /// </summary>
    private async Task TryRecordCostAsync(JobKey job, RunKind kind, decimal budgetUsd, decimal costUsd)
    {
        try
        {
            await jobs.RecordRunCostAsync(job, budgetUsd: budgetUsd, costUsd: costUsd, CancellationToken.None);
        }
        catch (Exception exception)
        {
            var details = SecretRedaction.For(secrets, SecretRedaction.WithheldReason)(exception.Message);
            Log.RunCostNotRecorded(logger, RunKindNames.Name(kind), job, details);
        }
    }

    private static decimal? CostOf(RunServiceResult ran) => ran switch
    {
        RunServiceResult.OversizedPrompt => 0,
        RunServiceResult.Finished finished => finished.Report.Record.Telemetry?.Finished?.TotalCostUsd,
        _ => throw new InvalidOperationException($"Unknown run service result {ran.GetType().Name}."),
    };
}
