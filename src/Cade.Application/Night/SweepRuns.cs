using Cade.Application.Ports;
using Cade.Application.Runs;
using Cade.Application.Runs.Kinds.Sweep;
using Cade.Domain.Jobs;
using Cade.Domain.Runs;
using Microsoft.Extensions.Logging;

namespace Cade.Application.Night;

public sealed class SweepRuns(
    NightRuns runs, IHandoffStore handoffs, IFindingStore findings, ISecretStore secrets, ILogger<SweepRuns> logger)
{
    // The findings are recorded whatever the outcome, because a run that its budget, its timeout or a stop cut has already
    // paid for the lines it wrote.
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
            return failure;
        }

        var problems = await RecordFindingsAsync(job, report.Record.Identity.Run);
        return report.Outcome == RunOutcome.Swept
            ? new NightRunResult.Ended(JobProgress.Swept, FindingsWaiting: 0)
            : new NightRunResult.Failed(string.Join(", ", [NightRunFailures.ReasonOf(report), .. problems]));
    }

    // Returns what was wrong with the findings file. The write uses CancellationToken.None, so a stop does not lose findings.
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
