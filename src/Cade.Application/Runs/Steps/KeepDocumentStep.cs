using Cade.Application.Ports.Runs;

namespace Cade.Application.Runs.Steps;

public sealed class KeepDocumentStep(IAgentDocumentStore documents) : IRunStep
{
    public Task<StepResult> RunAsync(RunContext context, CancellationToken ct)
    {
        if (documents.Keep(context.Run.Id, context.Prepared.Secrets.Redact) is { } outcome)
        {
            context.Run.RecordDocument(outcome);
        }

        return Task.FromResult(StepResult.Continue);
    }
}
