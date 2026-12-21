using Cade.Domain.Agents;

namespace Cade.Domain.Planning;

// The planner's answer. Refused holds the problems of a split that follows the schema and breaks a rule of
// SplitProposal.TryCreate, so that the next attempt can show them to the planner.
public abstract record SplitAnswer : IStructuredAnswer
{
    public sealed record Accepted(SplitProposal Proposal) : SplitAnswer;

    public sealed record Refused(IReadOnlyList<string> Problems) : SplitAnswer;
}
