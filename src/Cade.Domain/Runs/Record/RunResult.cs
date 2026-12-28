using Cade.Domain.Runs.AgentDocuments;

namespace Cade.Domain.Runs.Record;

public sealed record RunResult(
    RunOutcome Outcome, IReadOnlyList<string> Errors, DateTimeOffset StartedAt, TimeSpan Duration,
    AgentDocumentOutcome? Document)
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
