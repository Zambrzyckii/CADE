using Cade.Application.Runs.Kinds;
using Cade.Application.Telemetry;
using Microsoft.Extensions.Logging;

namespace Cade.Application.Runs;

public sealed class RunPipeline(IEnumerable<RunKindDefinition> kinds, ILogger<RunPipeline> logger)
{
    public async Task RunAsync(RunContext context, CancellationToken ct)
    {
        foreach (var step in RunKindDefinition.For(kinds, context.Request).Steps)
        {
            ct.ThrowIfCancellationRequested();
            var name = step.GetType().Name;
            Log.StepStarted(logger, name);
            using var span = Spans.StartStep(step);
            var result = await Spans.InsideAsync(span, () => step.RunAsync(context, ct), ct);
            Spans.EndStep(span, result);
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
