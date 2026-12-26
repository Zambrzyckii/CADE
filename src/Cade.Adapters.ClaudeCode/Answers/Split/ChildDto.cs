using Cade.Domain.Planning;
using Cade.Domain.Tasks;

namespace Cade.Adapters.ClaudeCode.Answers.Split;

internal sealed record ChildDto(
    string Title,
    string Goal,
    string AcceptanceCriteria,
    TaskKind Kind,
    int[] DependsOn,
    string? Area = null,
    string? OutOfScope = null)
{
    public SplitChild ToChild() => new(
        new IssueBody(
            Title: TaskTitle.Parse(Title),
            Goal: Goal,
            AcceptanceCriteria: AcceptanceCriteria,
            Kind: Kind,
            Area: Area,
            OutOfScope: OutOfScope),
        DependsOn);
}
