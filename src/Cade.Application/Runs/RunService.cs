using Cade.Application.Agents;
using Cade.Application.Runs.Kinds;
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
        var preparing = await preparation.PrepareAsync(request, ct);
        if (preparing is not RunPreparationResult.Prepared { Run: var prepared })
        {
            return preparing is RunPreparationResult.OversizedPrompt oversized
                ? new RunServiceResult.OversizedPrompt(oversized.Problem)
                : throw new InvalidOperationException($"Unknown run preparation result {preparing.GetType().Name}.");
        }

        var definition = RunKindDefinition.For(kinds, request);
        var started = clock.GetTimestamp();
        var run = Run.Start(
            kind: definition.Kind,
            task: request.Spec,
            repository: request.Repository,
            baseBranch: request.BaseBranch,
            startedAt: clock.GetUtcNow(),
            sequence: SequenceOf(request));
        var context = new RunContext(run, prepared, request, definition.ProfileFrom(profiles.Get(definition.OptionsName)));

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

        return new RunServiceResult.Finished(await finalizer.FinishAsync(context, clock.GetElapsedTime(started)));
    }

    // The number of the run among the runs of its kind in the attempt, which RunId.For puts in the run id.
    private static int SequenceOf(RunRequest request) => request switch
    {
        ImplementRequest => 1,
        FixRequest fix => fix.Round,
        ContinueRequest continued => continued.Round,
        ReviewRequest review => review.Round,
        _ => throw new InvalidOperationException($"Unknown run request {request.GetType().Name}."),
    };
}
