using Cade.Domain.Agents;

namespace Cade.Domain.Planning;

public abstract record SplitAnswer : IStructuredAnswer
{
    public sealed record Accepted(SplitProposal Proposal) : SplitAnswer;

    public sealed record Refused(IReadOnlyList<string> Problems) : SplitAnswer;
}
