using Cade.Domain.Agents;

namespace Cade.Domain.Planning;

/// <summary>
/// <see cref="Refused"/> holds the problems that <see cref="SplitProposal.TryCreate"/> found in a split that follows the schema.
/// </summary>
public abstract record SplitAnswer : IStructuredAnswer
{
    public sealed record Accepted(SplitProposal Proposal) : SplitAnswer;

    public sealed record Refused(IReadOnlyList<string> Problems) : SplitAnswer;
}
