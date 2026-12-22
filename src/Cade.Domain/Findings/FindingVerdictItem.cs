using Cade.Domain.Planning;
using Cade.Domain.Repositories;

namespace Cade.Domain.Findings;

// One verdict of a checked triage. The case says which verdict it is and holds what that verdict needs.
public abstract record FindingVerdictItem(FindingKey Finding, string Reason)
{
    public sealed record File(FindingKey Finding, string Reason, IssueBody Issue) : FindingVerdictItem(Finding, Reason);

    public sealed record Reject(FindingKey Finding, string Reason) : FindingVerdictItem(Finding, Reason);

    public sealed record DuplicateOfFinding(FindingKey Finding, string Reason, FindingKey Original)
        : FindingVerdictItem(Finding, Reason);

    public sealed record DuplicateOfIssue(FindingKey Finding, string Reason, IssueNumber Original)
        : FindingVerdictItem(Finding, Reason);
}
