using Cade.Application.Verification.Changes;
using Cade.Application.Verification.Checks;
using Cade.Domain.Tasks;

namespace Cade.Application.Verification.Ladder;

// OwnChanges is what the size limit and the integrity rules judge. On a continued pull request it is the change from the
// branch tip at the start of the attempt, without the owner's own commits, and otherwise it is Changes.
public sealed record LadderEvidence(
    TaskSpec Spec, VerificationRules Project, ChangeSet Changes, ChangeSet OwnChanges, IReadOnlyList<CheckResult> Checks,
    string? PendingAtBase, string? PendingAtHead);
