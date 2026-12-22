using Cade.Application.Ports;
using Cade.Application.Runs;
using Cade.Application.Runs.Kinds.Triage;
using Cade.Domain.Findings;
using Cade.Domain.Jobs;
using Cade.Domain.Repositories;
using Cade.Domain.Runs;
using Microsoft.Extensions.Logging;

namespace Cade.Application.Night;

public sealed class TriageRuns(
    NightRuns runs, IFindingStore findings, IRepositoryHost host, IRunEvidenceStore evidence, FindingFiling filing,
    ISecretStore secrets, TimeProvider clock, ILogger<TriageRuns> logger)
{
    // What a triage of the repository would judge, or null when no finding waits, whatever run and night reported it.
    public async Task<TriageInput?> FindInputAsync(RepositoryId repository, CancellationToken ct)
    {
        var waiting = await findings.UntriagedCountAsync(repository, ct);
        if (waiting == 0)
        {
            return null;
        }

        var since = clock.GetUtcNow().AddDays(-TriageInput.ContextDays);
        return TriageInput.For(
            untriaged: await findings.UntriagedAsync(repository, TriageInput.MaxToJudge, ct),
            untriagedCount: waiting,
            judged: await findings.TriagedSinceAsync(repository, since, TriageInput.MaxContext, ct),
            openIssues: await host.ListOpenIssuesAsync(repository, secrets.Read(), ct));
    }

    public async Task<NightRunResult> RunAsync(NightJob job, TriageInput input, CancellationToken ct)
    {
        var request = new TriageRequest(
            Spec: JobSpecs.For(job.Project, RunKind.Triage, job.Night),
            Repository: job.Repository,
            BaseBranch: job.BaseBranch,
            JobKey: job.Key,
            Night: job.Night,
            Triage: input);
        var ran = await runs.RunAsync(job.Key, request, ct);
        if (NightRunFailures.TryFail(RunKind.Triage, ran, out var report, out var failure))
        {
            return failure;
        }

        if (report.Outcome != RunOutcome.Triaged)
        {
            return new NightRunResult.Failed(NightRunFailures.ReasonOf(report));
        }

        var run = report.Record.Identity.Run;
        var returned = report.Record.Telemetry?.Answer as UncheckedTriage
            ?? throw new InvalidOperationException($"The triage run {run} finished without an answer.");
        return await SettleAsync(job, input, run, TriageAnswers.For(returned, input, secrets.Read().Redact));
    }

    // The answer is paid for, so every write uses CancellationToken.None and a stop does not lose it. The store refuses the
    // verdicts of a run that holds no recorded answer, so the answer is saved first.
    private async Task<NightRunResult> SettleAsync(NightJob job, TriageInput input, RunId run, TriageAnswer answer)
    {
        await evidence.SaveTriageAsync(run, answer, CancellationToken.None);
        switch (answer)
        {
            case TriageAnswer.Accepted accepted:
                var filed = await filing.FileAsync(
                    job.Key, run, job.Repository, accepted, input.ToJudge, CancellationToken.None);
                Log.TriageApplied(logger, run.Value, accepted.Items.Count, filed, input.Waiting);
                return new NightRunResult.Ended(JobProgress.Triaged, input.Waiting);
            case TriageAnswer.Refused refused:
                return new NightRunResult.Failed($"CADE refused the answer of the triage, {refused.Problems[0]}");
            default:
                throw new InvalidOperationException($"Unknown triage answer {answer.GetType().Name}.");
        }
    }
}
