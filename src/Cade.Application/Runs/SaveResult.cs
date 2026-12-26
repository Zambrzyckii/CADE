namespace Cade.Application.Runs;

public abstract record SaveResult
{
    public sealed record Saved(string Location) : SaveResult;

    /// <summary>Reason is also the last error of the run record.</summary>
    public sealed record NotSaved(string Reason) : SaveResult;
}
