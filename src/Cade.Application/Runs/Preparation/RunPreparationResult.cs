namespace Cade.Application.Runs.Preparation;

public abstract record RunPreparationResult
{
    public sealed record Prepared(PreparedRun Run) : RunPreparationResult;

    /// <summary>No run exists.</summary>
    public sealed record OversizedPrompt(string Problem) : RunPreparationResult;
}
