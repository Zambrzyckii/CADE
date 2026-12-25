using Cade.Application.Verification.Changes;

namespace Cade.Application.Policy;

/// <summary>
/// Category is the first fired never-alone category in the order of <see cref="NeverAloneCategory.All"/>.
/// Without one it is the first routine category whose conditions all hold, and else the default category.
/// Fired lists every fired rule in that order.
/// HeldWorkflows lists the changes whose path or old path is under <see cref="PolicyGate.WorkflowPrefix"/>.
/// A path that is the workflows folder or .github itself counts too, and letter case is ignored.
/// </summary>
public sealed record GateResult(string Category, IReadOnlyList<FiredRule> Fired, IReadOnlyList<FileChange> HeldWorkflows)
{
    public bool IsRoutine => Fired.Count == 0;

    public bool HoldsWorkflows => HeldWorkflows.Count > 0;
}
