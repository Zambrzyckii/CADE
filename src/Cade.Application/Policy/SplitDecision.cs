using Cade.Domain.Planning;
using Cade.Domain.Runs;

namespace Cade.Application.Policy;

// The split a plan run proposed, which waits for the owner's /approve or /reject as an open approve_split decision.
public sealed record SplitDecision(SplitProposal Proposal, RunId PlanRun)
{
    public const string Category = "split";
    public const int MaxRejections = 2;
}
