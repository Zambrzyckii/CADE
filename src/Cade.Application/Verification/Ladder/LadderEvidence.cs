using Cade.Application.Ports;
using Cade.Application.Verification.Changes;
using Cade.Application.Verification.Checks;
using Cade.Domain.Tasks;

namespace Cade.Application.Verification.Ladder;

/// <summary>
/// OwnChanges is what the size limit and the integrity rules judge.
/// On a continued pull request it is the change from the branch tip at the start of the attempt, without the owner's commits.
/// Otherwise it is Changes.
/// PendingAtBase and PendingAtHead are null when the project has no pending file.
/// </summary>
public sealed record LadderEvidence(
    TaskSpec Spec, VerificationRules Project, ChangeSet Changes, ChangeSet OwnChanges, IReadOnlyList<CheckResult> Checks,
    FileAtCommit? PendingAtBase, FileAtCommit? PendingAtHead);
