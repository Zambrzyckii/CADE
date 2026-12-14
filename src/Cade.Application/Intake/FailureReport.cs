using System.Globalization;
using System.Text;
using Cade.Domain.Reviews;

namespace Cade.Application.Intake;

public static class FailureReport
{
    public const int MaxDetailBytes = 8 * 1024;

    private const string Purpose = "failure-report";
    private const string Opening = "CADE stopped working on this task and needs you.";
    private const string NoReason = "no reason was recorded";
    private const string Closing = "Reply /retry and a hint to start a new attempt with the hint added to the task, or close the issue to stop.";
    private const int SmallestLimit = 64;

    // The purpose of the report and of its label for the waiting period that began at stateSince. The queue builds the
    // key of FailureReported from it too, so the poller and the queue agree on one key.
    public static string PurposeFor(DateTimeOffset stateSince) =>
        string.Create(CultureInfo.InvariantCulture, $"{Purpose}-{stateSince.ToUnixTimeSeconds()}");

    // The comment for an issue task in needs_human, at most CommentText.MaxBytes. When the parts together are too long,
    // every cut part gets half the limit again until they fit.
    public static string For(string? reason, AttemptEvidence evidence)
    {
        var limit = MaxDetailBytes;
        var text = Build(reason, evidence, limit);
        while (Encoding.UTF8.GetByteCount(text) > CommentText.MaxBytes && limit > SmallestLimit)
        {
            limit /= 2;
            text = Build(reason, evidence, limit);
        }

        return Encoding.UTF8.GetByteCount(text) > CommentText.MaxBytes ? CommentText.Cut(text, CommentText.MaxBytes) : text;
    }

    private static string Build(string? reason, AttemptEvidence evidence, int limit)
    {
        var parts = new List<string>
        {
            Opening,
            string.IsNullOrWhiteSpace(reason) ? NoReason : CommentText.Fenced(CommentText.Cut(reason, limit)),
        };

        var failures = evidence.Verification?.Failures ?? [];
        if (failures.Count > 0)
        {
            var checks = new StringBuilder("### Checks that failed");
            foreach (var rung in failures)
            {
                checks.Append('\n').Append(rung.Rung).Append(", ").Append(rung.Summary);
                if (!string.IsNullOrEmpty(rung.Details))
                {
                    checks.Append('\n').Append(CommentText.Fenced(CommentText.Cut(rung.Details, limit)));
                }
            }

            parts.Add(checks.ToString());
        }

        if (evidence.Verdict is { Decision: ReviewDecision.RequestChanges } verdict)
        {
            var reasons = string.Join('\n', verdict.Reasons.Select(item => $"- {item}"));
            parts.Add("### Reviewer\n" + CommentText.Fenced(CommentText.Cut(reasons, limit)));
        }

        if (evidence.RunIds.Count > 0)
        {
            parts.Add("Runs of this attempt\n" + string.Join('\n', evidence.RunIds.Select(run => $"- `{run.Value}`")));
        }

        parts.Add(Closing);
        return string.Join("\n\n", parts);
    }
}
