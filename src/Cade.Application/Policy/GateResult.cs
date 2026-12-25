using Cade.Application.Verification.Changes;

namespace Cade.Application.Policy;

public sealed record GateResult(string Category, IReadOnlyList<FiredRule> Fired, IReadOnlyList<FileChange> HeldWorkflows)
{
    public bool IsRoutine => Fired.Count == 0;

    public bool HoldsWorkflows => HeldWorkflows.Count > 0;
}
