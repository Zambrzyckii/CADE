namespace Cade.Application.Tasks;

public abstract record FixPolicyResult
{
    public sealed record StartFix(string Brief, bool UsesSizeRound) : FixPolicyResult;

    public sealed record Stop(StageResult Result) : FixPolicyResult;

    /// <summary>The change stayed over the size limit after a size round, and Reason is the reason for needs_human.</summary>
    public sealed record StopOversize(string Reason) : FixPolicyResult;
}
