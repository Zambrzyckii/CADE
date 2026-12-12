namespace Cade.Domain.Runs;

public sealed record RunResult(
    RunOutcome Outcome, Uri? PullRequest, IReadOnlyList<string> Errors, DateTimeOffset StartedAt, TimeSpan Duration);
