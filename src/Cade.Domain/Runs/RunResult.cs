namespace Cade.Domain.Runs;

public sealed record RunResult(
    RunOutcome Outcome, Uri? PullRequest, IReadOnlyList<string> Errors, DateTimeOffset StartedAt, TimeSpan Duration)
{
    public string? Error => Errors.Count == 0 ? null : Errors.Aggregate(JoinTwo);

    private static string JoinTwo(string earlier, string next)
    {
        if (string.IsNullOrEmpty(earlier))
        {
            return next;
        }

        return $"{(earlier.EndsWith('.') ? earlier[..^1] : earlier)}. Also {next}";
    }
}
