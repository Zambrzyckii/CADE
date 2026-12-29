using System.Diagnostics;
using Cade.Application.Agents.RoleSettings;
using Cade.Application.Ports.Runs;
using Cade.Application.Runs.Events;
using Cade.Application.Runs.Kinds;
using Cade.Application.Runs.Preparation;
using Cade.Application.Telemetry;
using Cade.Domain.Runs;
using Microsoft.Extensions.Logging;

namespace Cade.Application.Runs;

public sealed class RunService(
    RunPreparation preparation, RunPipeline pipeline, RunFinalizer finalizer, IEnumerable<RunKindDefinition> kinds,
    RoleProfiles profiles, TimeProvider clock, ILogger<RunService> logger, IRunEvents events,
    ILogger<RunEventPublisher> eventLogger)
{
    public async Task<RunServiceResult> RunAsync(RunRequest request, CancellationToken ct)
    {
        var definition = RunKindDefinition.For(kinds, request);
        var values = await profiles.CurrentAsync(definition.Role, ct);

        return await RunAsync(request, values, ct);
    }

    public async Task<RunServiceResult> RunAsync(RunRequest request, RoleValues values, CancellationToken ct)
    {
        var definition = RunKindDefinition.For(kinds, request);
        using var span = Spans.StartRun(definition.Kind);
        return await Spans.InsideAsync(span, () => RunWithinSpanAsync(definition, request, values, span, ct), ct);
    }

    private async Task<RunServiceResult> RunWithinSpanAsync(
        RunKindDefinition definition, RunRequest request, RoleValues values, Activity? span, CancellationToken ct)
    {
        var preparing = await preparation.PrepareAsync(request, ct);
        if (preparing is not RunPreparationResult.Prepared { Run: var prepared })
        {
            Spans.Fail(span);
            return preparing is RunPreparationResult.OversizedPrompt oversized
                ? new RunServiceResult.OversizedPrompt(oversized.Problem)
                : throw new InvalidOperationException($"Unknown run preparation result {preparing.GetType().Name}.");
        }

        var started = clock.GetTimestamp();
        var run = Run.Start(
            kind: definition.Kind,
            task: request.Spec,
            repository: request.Repository,
            baseBranch: request.BaseBranch,
            startedAt: clock.GetUtcNow(),
            sequence: request.Sequence,
            job: request.Job,
            attempt: request.Attempt);
        var publisher = new RunEventPublisher(
            events: events, run: run.Id, redact: prepared.Secrets.Redact, clock: clock, logger: eventLogger);
        var context = new RunContext(
            Run: run,
            Prepared: prepared,
            Request: request,
            Profile: definition.ProfileFrom(values),
            Shape: definition.Shape,
            Events: publisher);

        using var scope = Log.RunScope(logger, run.Id.Value, run.Spec.Id.Value);
        publisher.Started(definition.Kind, context.Profile.Model, request);
        try
        {
            await pipeline.RunAsync(context, ct);
        }
        catch (OperationCanceledException) when (ct.IsCancellationRequested)
        {
            run.Finish(RunOutcome.Cancelled);
        }
        catch (Exception exception)
        {
            Log.RunFailed(logger, prepared.Secrets.Redact(exception.ToString()));
            run.Finish(RunOutcome.OrchestratorError, exception.Message);
        }

        var elapsed = clock.GetElapsedTime(started);
        var report = await finalizer.FinishAsync(context, elapsed);
        var finished = report.Record.Telemetry?.Finished;
        publisher.Finished(report.Outcome, elapsed, finished?.NumTurns, finished?.TotalCostUsd);
        Spans.EndRun(span, report, context.Profile);
        RunMetrics.Record(definition.Kind, report.Outcome, elapsed, report.Record.Telemetry?.Finished?.TotalCostUsd);
        return new RunServiceResult.Finished(report);
    }
}
