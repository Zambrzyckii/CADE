using System.Globalization;
using Cade.Application.Delivery;
using Cade.Domain.Reviews;

namespace Cade.Application.Tasks;

public static class LadderNotes
{
    public static IReadOnlyList<StepNote> For(Attempt attempt)
    {
        var notes = new List<StepNote>();
        notes.AddRange((attempt.Verification?.Rungs ?? []).Select(rung => new StepNote(rung.Rung, rung.Summary) { Quoted = true }));
        if (attempt.Verdict is { Decision: ReviewDecision.Approve } verdict)
        {
            var text = verdict.Recommendation == MergeRecommendation.MergeAsIs ? "approved, merge as is" : "approved, needs the owner";
            notes.Add(new StepNote(
                "Review",
                verdict.Findings.Count > 0
                    ? string.Create(CultureInfo.InvariantCulture, $"{text}, {verdict.Findings.Count} non-blocking findings")
                    : text));
        }

        var fixes = string.Join(", ", attempt.Fixes.Select(fix => fix.Record.Identity.Run.Value));
        notes.Add(new StepNote(
            "Fix rounds",
            attempt.Fixes.Count == 0 ? "0" : string.Create(CultureInfo.InvariantCulture, $"{attempt.Fixes.Count} ({fixes})")));
        return notes;
    }
}
