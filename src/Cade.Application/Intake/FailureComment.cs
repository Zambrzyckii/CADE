using System.Text;
using Cade.Application.Outbox;
using Cade.Domain.Repositories;
using Cade.Domain.Reviews;

namespace Cade.Application.Intake;

public static class FailureComment
{
    public const int MaxDetailBytes = 8 * 1024;

    private const string Purpose = "failure-report";
    private const string Opening = "CADE stopped working on this task and needs you.";
    private const string NoReason = "no reason was recorded";
    private const string Closing =
        "Reply /retry and a hint to start a new attempt with the hint added to the task, or close the issue to stop.";
    private const int SmallestLimit = 64;
    private const int FenceSlack = 16;

    // The purpose of the report and of its label for the waiting period that began at stateSince. The issue ledger builds the
    // key of FailureReported from it too, so the poller and the issue ledger agree on one key.
    public static OutboxPurpose PurposeFor(DateTimeOffset stateSince) =>
        OutboxPurpose.For(Purpose, stateSince.ToUnixTimeSeconds());

    // The comment for an issue task in needs_human, at most CommentText.MaxBytes. When the parts together are too long,
    // every cut part gets half the limit again, down to SmallestLimit. When they still do not fit, the evidence is left
    // out and only the reason is cut to what remains, so the opening, the proposed epic and the closing line are never cut.
    public static string For(string? reason, AttemptEvidence evidence, IssueNumber? proposedSplit)
    {
        // CommentBudget.Fit starts at the room left for one part, and this limit starts at MaxDetailBytes for every part.
        for (var limit = MaxDetailBytes; limit >= SmallestLimit; limit /= 2)
        {
            var text = Build(reason, evidence, proposedSplit, limit);
            if (Encoding.UTF8.GetByteCount(text) <= CommentText.MaxBytes)
            {
                return text;
            }
        }

        // CommentBudget.Fit would try the whole room first, but here the reason gets one cut, to half the room less FenceSlack.
        var empty = new AttemptEvidence([], null, null, null);
        var room = CommentText.MaxBytes - Encoding.UTF8.GetByteCount(Build("", empty, proposedSplit, 0));
        return Build(reason, empty, proposedSplit, Math.Max(room / 2 - FenceSlack, 0));
    }

    private static string Build(string? reason, AttemptEvidence evidence, IssueNumber? proposedSplit, int limit)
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
                var text = string.IsNullOrEmpty(rung.Details) ? rung.Summary : $"{rung.Summary}\n{rung.Details}";
                checks.Append('\n').Append(rung.Rung).Append('\n').Append(CommentText.Fenced(CommentText.Cut(text, limit)));
            }

            parts.Add(checks.ToString());
        }

        if (evidence.Verdict is { Approval: ReviewApproval.RequestChanges } verdict)
        {
            var reasons = string.Join('\n', verdict.Reasons.Select(item => $"- {item}"));
            parts.Add("### Reviewer\n" + CommentText.Fenced(CommentText.Cut(reasons, limit)));
        }

        if (evidence.SplitProblems is { Count: > 0 } problems)
        {
            var lines = string.Join('\n', problems.Select(problem => $"- {problem}"));
            parts.Add("### Split problems\n" + CommentText.Fenced(CommentText.Cut(lines, limit)));
        }

        if (evidence.RunIds.Count > 0)
        {
            parts.Add("Runs of this attempt\n" + string.Join('\n', evidence.RunIds.Select(run => $"- `{run.Value}`")));
        }

        if (proposedSplit is { } number)
        {
            parts.Add(
                $"CADE filed #{number} as a proposed epic. Add the label agent to it to run the planner, or close it. "
                + "Close this issue once the split is on its way.");
        }

        parts.Add(Closing);
        return string.Join("\n\n", parts);
    }
}
