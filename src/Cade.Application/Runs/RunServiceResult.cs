namespace Cade.Application.Runs;

public abstract record RunServiceResult
{
    public sealed record Finished(RunReport Report) : RunServiceResult;

    // RunPreparationResult.OversizedPrompt passed on. No run started and no record was written.
    public sealed record OversizedPrompt(string Problem) : RunServiceResult;
}
