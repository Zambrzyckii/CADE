using Cade.Application.Verification.Changes;

namespace Cade.Application.Policy;

// Category is the first fired never-alone category in NeverAloneCategory.All order, else the first routine category whose
// conditions all hold, else the default category. Fired lists every fired rule in that order. HeldWorkflows lists the
// changes whose path or old path starts with PolicyGate.WorkflowPrefix or equals the workflows folder or .github itself, ignoring
// letter case.
public sealed record GateResult(string Category, IReadOnlyList<FiredRule> Fired, IReadOnlyList<FileChange> HeldWorkflows)
{
    public bool IsRoutine => Fired.Count == 0;

    public bool HoldsWorkflows => HeldWorkflows.Count > 0;
}
