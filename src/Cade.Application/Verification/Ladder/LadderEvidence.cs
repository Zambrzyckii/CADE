using Cade.Application.Verification.Changes;
using Cade.Application.Verification.Checks;
using Cade.Domain.Tasks;

namespace Cade.Application.Verification.Ladder;

public sealed record LadderEvidence(
    TaskSpec Task, ProjectVerification Project, ChangeSet Changes, IReadOnlyList<CheckResult> Checks,
    string? PendingAtBase, string? PendingAtHead)
{
    // Set on a continued pull request: the change from the last commit CADE pushed, without the owner's own commits.
    public ChangeSet? AgentChanges { get; init; }

    // What the size limit and the integrity rules judge.
    public ChangeSet OwnChanges => AgentChanges ?? Changes;
}
