using Cade.Domain.Runs;
using Microsoft.Extensions.Logging;

namespace Cade.Application.Runs;

public sealed class RunService(
    RunPreparation preparation, RunPipeline pipeline, RunFinalizer finalizer, TimeProvider clock, ILogger<RunService> logger)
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

        var started = clock.GetTimestamp();
        var run = Run.Start(request.Kind, request.Spec, request.Repository, request.BaseBranch, clock.GetUtcNow(), request.Sequence);
        var context = new RunContext(run, prepared, request);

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
}
