using Cade.Application.Night.JobRuns;
using Cade.Application.Ports;
using Cade.Application.Ports.Night;
using Cade.Application.Ports.Runs;
using Cade.Application.Runs;
using Cade.Application.Runs.Kinds.Sweep;
using Cade.Application.Tasks;
using Cade.Domain.Jobs;
using Cade.Domain.Runs;
using Microsoft.Extensions.Logging;

namespace Cade.Application.Night.Sweep;

public sealed class SweepRuns(
    NightRuns runs, IHandoffStore handoffs, IFindingStore findings, ISecretStore secrets, ILogger<SweepRuns> logger)
{
    /// <summary>
    /// The findings are recorded whatever the outcome.
    /// A run that its budget, its timeout or a stop cut has already paid for the lines it wrote.
    /// </summary>
    public async Task<NightRunResult> RunAsync(NightJob job, CancellationToken ct)
    {
        var request = new SweepRequest(
            Spec: JobSpecs.For(job.Project, RunKind.Sweep, job.Night),
            Repository: job.Repository,
            BaseBranch: job.BaseBranch,
            JobKey: job.Key,
            Night: job.Night);
        var ran = await runs.RunAsync(job.Key, request, ct);
        if (NightRunFailures.TryFail(RunKind.Sweep, ran, out var report, out var failure))
        {
            return failure with { FindingsWaiting = await CountWaitingAsync(job) };
        }

        var problems = await RecordFindingsAsync(job, report.Record.Identity.Run);
        var waiting = await CountWaitingAsync(job);
        return report.Outcome == RunOutcome.Swept
            ? new NightRunResult.Ended(JobProgress.Swept, waiting)
            : new NightRunResult.Failed(string.Join(", ", [NightRunFailures.ReasonOf(report), .. problems]), waiting);
    }

    /// <summary>
    /// The number is only for the job, so a failure to read it is logged and does not change how the sweep ended.
    /// </summary>
    private async Task<int?> CountWaitingAsync(NightJob job)
    {
        try
        {
            return await findings.UntriagedCountAsync(job.Repository, CancellationToken.None);
        }
        catch (Exception exception)
        {
            var details = SecretRedaction.For(secrets, SecretRedaction.WithheldReason)(exception.Message);
            Log.WaitingFindingsNotCounted(logger, job.Key, details);
            return null;
        }
    }

    /// <summary>The write uses CancellationToken.None, so a stop does not lose findings.</summary>
    private async Task<IReadOnlyList<string>> RecordFindingsAsync(NightJob job, RunId run)
    {
        if (handoffs.ReadFindings(run) is not { } file)
        {
            Log.SweepFindingsRecorded(logger, run.Value, 0);
            return [];
        }

        var loaded = secrets.Read();
        var swept = SweepFindings.For(file.Lines, run, job.Key, job.Repository, loaded.Redact);
        await findings.RecordAsync(swept, CancellationToken.None);
        Log.SweepFindingsRecorded(logger, run.Value, swept.Count);

        List<string> problems = [.. file.Problems.Select(loaded.Redact)];
        if (file.Cut)
        {
            problems.Add("the findings file is over its size limit and was cut");
        }

        if (problems.Count > 0)
        {
            Log.SweepFindingsIncomplete(logger, run.Value, string.Join(", ", problems));
        }

        return problems;
    }
}
