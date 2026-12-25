namespace Cade.Application.Runs;

public abstract record RunServiceResult
{
    public sealed record Finished(RunReport Report) : RunServiceResult;

    /// <summary>No run started and no record was written.</summary>
    public sealed record OversizedPrompt(string Problem) : RunServiceResult;
}
