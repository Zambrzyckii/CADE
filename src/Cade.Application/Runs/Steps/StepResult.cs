using Cade.Domain.Runs;

namespace Cade.Application.Runs.Steps;

public sealed record StepResult
{
    private StepResult(RunOutcome? outcome, string? error)
    {
        Outcome = outcome;
        Error = error;
    }

    public static StepResult Continue { get; } = new(null, null);

    public RunOutcome? Outcome { get; }

    public string? Error { get; }

    public static StepResult Finish(RunOutcome outcome, string? error = null) => new(outcome, error);
}
