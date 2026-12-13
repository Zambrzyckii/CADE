using Cade.Domain.Reviews;

namespace Cade.Domain.Agents;

public sealed record VerdictReturned(ReviewVerdict Verdict) : AgentEvent;
