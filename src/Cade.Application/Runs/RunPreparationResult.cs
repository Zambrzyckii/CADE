namespace Cade.Application.Runs;

public abstract record RunPreparationResult
{
    public sealed record Prepared(PreparedRun Run) : RunPreparationResult;

    /// <summary>No run exists.</summary>
    public sealed record OversizedPrompt(string Problem) : RunPreparationResult;
}
