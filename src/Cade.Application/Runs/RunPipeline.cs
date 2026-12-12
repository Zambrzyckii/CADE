using Cade.Application.Runs.Steps;
using Microsoft.Extensions.Logging;

namespace Cade.Application.Runs;

public sealed class RunPipeline(IEnumerable<IRunStep> steps, ILogger<RunPipeline> logger)
{
    public async Task RunAsync(RunContext context, CancellationToken ct)
    {
        foreach (var step in steps)
        {
            ct.ThrowIfCancellationRequested();
            var name = step.GetType().Name;
            Log.StepStarted(logger, name);
            var result = await step.ExecuteAsync(context, ct);
            if (logger.IsEnabled(LogLevel.Information))
            {
                var finished = result.Outcome?.ToString() ?? "continue";
                Log.StepFinished(logger, name, finished);
            }

            if (result.Outcome is { } outcome)
            {
                context.Run.Finish(outcome, result.Error);
                return;
            }
        }

        throw new InvalidOperationException("The steps ended without an outcome. The last step must finish the run.");
    }
}
