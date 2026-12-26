using System.Globalization;
using Cade.Application.Delivery.PullRequests;
using Cade.Domain.Reviews;

namespace Cade.Application.Tasks;

public static class LadderNotes
{
    public static IReadOnlyList<StageNote> For(Attempt attempt)
    {
        var notes = new List<StageNote>();
        notes.AddRange((attempt.Verification?.Rungs ?? []).Select(rung => new StageNote(rung.Rung, rung.Summary)));
        if (attempt.Verdict is { Approval: ReviewApproval.Approve } verdict)
        {
            var text = verdict.Recommendation == MergeRecommendation.MergeAsIs
                ? "approved, merge as is"
                : "approved, needs the owner";
            notes.Add(StageNote.Trusted(
                "Review",
                verdict.Findings.Count > 0
                    ? string.Create(CultureInfo.InvariantCulture, $"{text}, {verdict.Findings.Count} non-blocking findings")
                    : text));
        }

        var fixes = string.Join(", ", attempt.Fixes.Select(fix => fix.Record.Identity.Run.Value));
        notes.Add(StageNote.Trusted(
            "Fix rounds",
            attempt.Fixes.Count == 0 ? "0" : string.Create(CultureInfo.InvariantCulture, $"{attempt.Fixes.Count} ({fixes})")));
        return notes;
    }
}
