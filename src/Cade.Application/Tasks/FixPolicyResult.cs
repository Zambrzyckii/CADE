namespace Cade.Application.Tasks;

public abstract record FixPolicyResult
{
    public sealed record StartFix(string Brief, bool UsesSizeRound) : FixPolicyResult;

    public sealed record Stop(StageResult Result) : FixPolicyResult;

    public sealed record StopOversize(string Reason) : FixPolicyResult;
}
