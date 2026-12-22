using Cade.Domain.Runs;

namespace Cade.Application.Runs.Steps;

public sealed class FinishSweptStep : IRunStep
{
    public Task<StepResult> RunAsync(RunContext context, CancellationToken ct) =>
        Task.FromResult(StepResult.Finish(RunOutcome.Swept));
}
