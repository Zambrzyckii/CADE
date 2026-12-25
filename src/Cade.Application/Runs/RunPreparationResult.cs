namespace Cade.Application.Runs;

public abstract record RunPreparationResult
{
    public sealed record Prepared(PreparedRun Run) : RunPreparationResult;

    /// <summary>
    /// The rendered prompt is over PromptTemplate.MaxPromptBytes, so no run exists.
    /// Problem names the kind, the size and the limit.
    /// </summary>
    public sealed record OversizedPrompt(string Problem) : RunPreparationResult;
}
