using Cade.Domain.Tasks;

namespace Cade.Application.Verification;

public sealed record LadderEvidence(
    TaskSpec Task, ProjectVerification Project, ChangeSet Changes, IReadOnlyList<CheckResult> Checks,
    string? PendingAtBase, string? PendingAtHead);
