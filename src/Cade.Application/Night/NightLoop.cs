using System.Globalization;
using Cade.Application.Intake;
using Cade.Application.Ports;
using Cade.Application.Tasks;
using Cade.Application.Telemetry;
using Cade.Domain.Errors;
using Cade.Domain.Jobs;
using Cade.Domain.Repositories;
using Cade.Domain.Runs;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace Cade.Application.Night;

public sealed class NightLoop(
    IOptions<IntakeOptions> intake, IOptions<NightOptions> options, IHarness harness, HarnessPreflight preflight,
    SelfStartCheck gate, IJobLedger jobs, SweepRuns sweeps, TriageRuns triages, ISecretStore secrets, TimeProvider clock,
    ILogger<NightLoop> logger)
{
    private const string Interrupted =
        "CADE stopped or lost the database before this night ended, and a night has one try, so nothing ran again";

    private static readonly JobEnd Done = new(JobOutcome.Done, Reason: null);

    /// <summary>
    /// A repository that fails is logged and the next one goes on.
    /// An error during a stop is logged too, because it can lose what a run has paid for.
    /// </summary>
    public async Task TickAsync(CancellationToken ct)
    {
        await EndInterruptedAsync(ct);
        if (NightWindow.For(options.Value, clock.GetLocalNow(), clock.LocalTimeZone) is not { } window)
        {
            return;
        }

        foreach (var configured in intake.Value.Repositories)
        {
            try
            {
                await VisitAsync(configured, window, ct);
            }
            catch (OperationCanceledException) when (ct.IsCancellationRequested)
            {
                throw;
            }
            catch (Exception exception)
            {
                Log.NightFailed(logger, window.Night, configured.Repository, Redact(exception.ToString()));
                ct.ThrowIfCancellationRequested();
            }
        }
    }

    /// <summary>
    /// Ticks follow one another and one worker owns the database, so every job without an outcome was interrupted.
    /// That holds outside the window too, where an earlier night may have left one.
    /// </summary>
    private async Task EndInterruptedAsync(CancellationToken ct)
    {
        foreach (var job in await jobs.EndInterruptedAsync(Interrupted, ct))
        {
            Log.NightInterrupted(logger, job.Night, job.Repository);
        }
    }

    /// <summary>
    /// The job is opened before anything else happens, so a night that starts is recorded whatever comes next.
    /// A repository that has a job is done for this night, however it ended.
    /// The end is written with CancellationToken.None, because a settled night must not be lost to a stop.
    /// </summary>
    private async Task VisitAsync(IntakeRepository configured, NightWindow window, CancellationToken ct)
    {
        var repository = RepositoryId.Parse(configured.Repository);
        if (await jobs.OpenAsync(repository, window, ct) is not { } job)
        {
            return;
        }

        using var span = Spans.StartNight(window.Night, repository);
        var outcome = await Spans.InsideAsync(span, async () =>
        {
            var end = await EndOfAsync(job, repository, BranchName.Parse(configured.BaseBranch), window, ct);
            var reason = end.Reason is null ? null : Redact(end.Reason);
            await jobs.FinishAsync(job, end.Outcome, reason, CancellationToken.None);
            if (reason is null)
            {
                Log.NightEnded(logger, window.Night, repository, end.Outcome);
            }
            else
            {
                Log.NightEndedWithReason(logger, window.Night, repository, end.Outcome, reason);
            }

            return end.Outcome;
        }, ct);
        Spans.EndNight(span, outcome);
    }

    /// <summary>
    /// Every failure becomes an end, because a job without one counts as interrupted, and only a stop leaves the job open.
    /// A failed run makes the whole night failed, and its reason stands before the one that ended the night.
    /// </summary>
    private async Task<JobEnd> EndOfAsync(
        JobKey job, RepositoryId repository, BranchName baseBranch, NightWindow window, CancellationToken ct)
    {
        Log.NightStarted(logger, window.Night, repository);
        var failures = new List<string>();
        JobEnd end;
        try
        {
            end = await FindRefusalAsync(job, repository, ct)
                ?? await RunAsync(NightJobFor(job, repository, baseBranch, window), window, failures, ct);
        }
        catch (Exception exception) when (!ct.IsCancellationRequested)
        {
            Log.NightFailed(logger, window.Night, repository.ToString(), Redact(exception.ToString()));
            end = new JobEnd(JobOutcome.Failed, exception.Message);
        }

        if (failures.Count == 0)
        {
            return end;
        }

        var reasons = end.Reason is { } last ? failures.Append(last) : failures;
        return new JobEnd(JobOutcome.Failed, string.Join(". ", reasons.Select(reason => reason.TrimEnd('.'))));
    }

    /// <summary>Null when the night may start a run.</summary>
    private async Task<JobEnd?> FindRefusalAsync(JobKey job, RepositoryId repository, CancellationToken ct)
    {
        try
        {
            preflight.Check(repository);
        }
        catch (InvalidInputException exception)
        {
            return new JobEnd(JobOutcome.PreflightFailed, exception.Message);
        }

        if (harness.FindSkill(repository, RunKind.Sweep) is null)
        {
            return new JobEnd(JobOutcome.NoSweepSkill, "the project has no sweep-skill.md");
        }

        var result = await gate.CheckAsync(repository, harness.ReadPolicy(repository).SelfStart, ct);
        await jobs.RecordGateAsync(job, result, ct);
        return result.IsOpen ? null : new JobEnd(JobOutcome.GateClosed, result.Rule);
    }

    /// <summary>
    /// The limits are checked before each run, and the triage reads its input only after that.
    /// The input lists the open issues on GitHub, and a failure of that list would hide that a limit ended the night.
    /// </summary>
    private async Task<JobEnd> RunAsync(NightJob job, NightWindow window, List<string> failures, CancellationToken ct)
    {
        if (await FindLimitAsync(RunKind.Sweep, window, ct) is { } beforeSweep)
        {
            return beforeSweep;
        }

        var swept = await sweeps.RunAsync(job, ct);
        await RecordAsync(job, swept, failures, ct);
        if (swept is NightRunResult.Unrecorded || !await triages.HasWaitingAsync(job.Repository, ct))
        {
            return Done;
        }

        if (await FindLimitAsync(RunKind.Triage, window, ct) is { } beforeTriage)
        {
            return beforeTriage;
        }

        await RecordAsync(job, await triages.RunAsync(job, ct), failures, ct);
        return Done;
    }

    private async Task<JobEnd?> FindLimitAsync(RunKind next, NightWindow window, CancellationToken ct)
    {
        var name = RunKindNames.Name(next);
        if (clock.GetUtcNow() >= window.End)
        {
            return new JobEnd(JobOutcome.WindowEnded, $"the window ended before the {name}");
        }

        var (maxRuns, maxCost) = (options.Value.MaxRunsPerNight, options.Value.MaxCostUsdPerNight);
        var totals = await jobs.NightTotalsAsync(window.Night, ct);
        if (totals.Runs >= maxRuns)
        {
            return CapReached(nameof(NightOptions.MaxRunsPerNight), $"{totals.Runs} runs of {maxRuns}");
        }

        return totals.CostUsd >= maxCost
            ? CapReached(nameof(NightOptions.MaxCostUsdPerNight), $"{totals.CostUsd:0.00####} USD of {maxCost:0.00####} USD")
            : null;

        JobEnd CapReached(string key, FormattableString used) => new(
            JobOutcome.CapReached,
            $"{NightOptions.SectionName}:{key} was reached before the {name}, {used.ToString(CultureInfo.InvariantCulture)}");
    }

    /// <summary>
    /// A stop ends a run with an outcome of its own.
    /// So a failed run of a stopping worker says nothing about the run and leaves the job open.
    /// A run that ended well did so before the stop.
    /// </summary>
    private async Task RecordAsync(NightJob job, NightRunResult result, List<string> failures, CancellationToken ct)
    {
        switch (result)
        {
            case NightRunResult.Ended ended:
                await jobs.RecordProgressAsync(job.Key, ended.Progress, ended.FindingsWaiting, CancellationToken.None);
                break;
            case NightRunResult.Failed failed:
                failures.Add(failed.Reason);
                if (failed.FindingsWaiting is { } waiting)
                {
                    await jobs.RecordProgressAsync(job.Key, JobProgress.None, waiting, CancellationToken.None);
                }

                ct.ThrowIfCancellationRequested();
                break;
            default:
                throw new InvalidOperationException($"Unknown night run result {result.GetType().Name}.");
        }
    }

    private NightJob NightJobFor(JobKey job, RepositoryId repository, BranchName baseBranch, NightWindow window) => new(
        Key: job,
        Repository: repository,
        BaseBranch: baseBranch,
        Project: harness.ProjectOf(repository)
            ?? throw new InvalidOperationException($"Repository '{repository}' has no project after its preflight."),
        Night: window.Night);

    private string Redact(string text) => SecretRedaction.For(secrets, SecretRedaction.WithheldReason)(text);

    private sealed record JobEnd(JobOutcome Outcome, string? Reason);
}
