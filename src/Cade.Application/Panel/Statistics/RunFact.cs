using Cade.Domain.Runs;

namespace Cade.Application.Panel.Statistics;

// Check is null for a run that was not checked.
public sealed record RunFact(
    RunKind Kind, DateTimeOffset StartedAt, TimeSpan Duration, RunOutcome Outcome, decimal? CostUsd, CheckFact? Check);
