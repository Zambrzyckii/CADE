namespace Cade.Application.Runs;

public abstract record RunPreparationResult
{
    public sealed record Prepared(PreparedRun Run) : RunPreparationResult;

    /// <summary>
    /// The rendered prompt is over <see cref="Cade.Application.Prompts.PromptTemplate.MaxPromptBytes"/>, so no run exists.
    /// </summary>
    public sealed record OversizedPrompt(string Problem) : RunPreparationResult;
}
