using Cade.Application.Verification;
using Cade.Domain.Reviews;

namespace Cade.Application.Tasks;

public static class FixBrief
{
    public const int MaxBytes = 24 * 1024;

    private const string TruncatedMarker = "[brief truncated]";

    // The summary leads each section, because a check that failed inside cade-check itself has no output to show.
    public static string For(VerificationReport report) =>
        Cut(string.Join("\n\n", report.Failures.Select(Section)));

    public static string For(ReviewVerdict verdict) =>
        Cut("## Review\n\nThe reviewer asked for these changes.\n\n" + string.Join('\n', verdict.Reasons.Select(reason => "- " + reason)));

    private static string Section(RungResult rung)
    {
        var body = rung.Details is null || rung.Details == rung.Summary ? rung.Summary : rung.Summary + "\n\n" + rung.Details;
        return $"## {rung.Rung}\n\n{body}";
    }

    private static string Cut(string text) => WholeLines.Within(text.Split('\n'), MaxBytes, TruncatedMarker);
}
