using System.Diagnostics;
using Cade.Application.Agents;
using Cade.Application.Runs.Kinds;
using Cade.Application.Telemetry;
using Cade.Domain.Runs;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace Cade.Application.Runs;

public sealed class RunService(
    RunPreparation preparation, RunPipeline pipeline, RunFinalizer finalizer, IEnumerable<RunKindDefinition> kinds,
    IOptionsMonitor<AgentProfileOptions> profiles, TimeProvider clock, ILogger<RunService> logger)
{
    public async Task<RunServiceResult> RunAsync(RunRequest request, CancellationToken ct)
    {
        var definition = RunKindDefinition.For(kinds, request);
        using var span = Spans.StartRun(definition.Kind);
        return await Spans.InsideAsync(span, () => RunWithinSpanAsync(definition, request, span, ct), ct);
    }

    private async Task<RunServiceResult> RunWithinSpanAsync(
        RunKindDefinition definition, RunRequest request, Activity? span, CancellationToken ct)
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
            job: request.Job);
        var context = new RunContext(
            run, prepared, request, definition.ProfileFrom(profiles.Get(definition.OptionsName)), definition.Shape);

        using var scope = Log.RunScope(logger, run.Id.Value, run.Spec.Id.Value);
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
        Spans.EndRun(span, report, context.Profile);
        RunMetrics.Record(definition.Kind, report.Outcome, elapsed, report.Record.Telemetry?.Finished?.TotalCostUsd);
        return new RunServiceResult.Finished(report);
    }
}
