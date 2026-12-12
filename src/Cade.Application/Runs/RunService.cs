using Cade.Domain.Runs;
using Microsoft.Extensions.Logging;

namespace Cade.Application.Runs;

public sealed class RunService(
    RunPreparation preparation, RunPipeline pipeline, RunFinalizer finalizer, TimeProvider clock, ILogger<RunService> logger)
{
    public async Task<RunReport> RunAsync(RunRequest request, CancellationToken ct)
    {
        var prepared = await preparation.PrepareAsync(request, ct);
        var started = clock.GetTimestamp();
        var run = Run.Start(request.Kind, request.Task, request.Repository, request.BaseBranch, clock.GetUtcNow());
        var context = new RunContext(run, prepared);

        using var scope = logger.BeginScope(
            new Dictionary<string, object> { ["RunId"] = run.Id.Value, ["TaskId"] = run.Task.Id.Value });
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

        return await finalizer.FinishAsync(context, clock.GetElapsedTime(started));
    }
}
