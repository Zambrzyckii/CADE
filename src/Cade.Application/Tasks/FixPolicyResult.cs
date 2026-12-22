namespace Cade.Application.Tasks;

public abstract record FixPolicyResult
{
    // The next state is fixing, with Brief as the text of the fix run.
    public sealed record StartFix(string Brief, bool UsesSizeRound) : FixPolicyResult;

    public sealed record Stop(StageResult Result) : FixPolicyResult;

    // The change stayed over the size limit after a size round. The next state is needs_human with Reason.
    public sealed record StopOversize(string Reason) : FixPolicyResult;
}
