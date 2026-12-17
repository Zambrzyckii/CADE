namespace Cade.Application.Runs;

public abstract record SaveResult
{
    public sealed record Saved(string Location) : SaveResult;

    // Reason is also the last error of the run record.
    public sealed record NotSaved(string Reason) : SaveResult;
}
