namespace Cade.Application.Runs.Preparation;

public abstract record RunPreparationResult
{
    public sealed record Prepared(PreparedRun Run) : RunPreparationResult;

    // No run exists.
    public sealed record OversizedPrompt(string Problem) : RunPreparationResult;
}
