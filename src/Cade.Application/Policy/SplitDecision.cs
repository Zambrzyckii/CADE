using Cade.Domain.Planning;
using Cade.Domain.Runs;

namespace Cade.Application.Policy;

public sealed record SplitDecision(SplitProposal Proposal, RunId PlanRun)
{
    public const string Category = "split";
    public const int MaxRejections = 2;
}
