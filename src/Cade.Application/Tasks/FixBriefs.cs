using Cade.Application.Verification;
using Cade.Application.Verification.Changes;
using Cade.Application.Verification.Ladder;
using Cade.Domain.Reviews;

namespace Cade.Application.Tasks;

public static class FixBriefs
{
    public const int MaxBytes = 24 * 1024;

    private const string TruncatedMarker = "[brief truncated]";

    // The summary leads each section, because a check that failed inside cade-check itself has no output to show.
    public static string For(VerificationReport report) =>
        Cut(string.Join("\n\n", report.Failures.Select(Section)));

    public static string For(ReviewVerdict verdict) =>
        Cut("## Review\n\nThe reviewer asked for these changes.\n\n" + string.Join('\n', verdict.Reasons.Select(reason => "- " + reason)));

    public static string ForOwnerRequest(string? request)
    {
        if (string.IsNullOrWhiteSpace(request))
        {
            return "## Owner request\n\nThe owner asked for a new attempt on the open pull request. Finish the task from the branch as it is.";
        }

        var lines = request.ReplaceLineEndings("\n").TrimEnd().Split('\n').SkipWhile(string.IsNullOrWhiteSpace);
        return Cut(
            "## Owner request\n\nThe owner reviewed the open pull request and asked for these changes.\n\n"
            + string.Join('\n', lines.Select(line => line.Length == 0 ? ">" : "> " + line)));
    }

    private static string Section(RungResult rung)
    {
        var body = rung.Details is null || rung.Details == rung.Summary ? rung.Summary : rung.Summary + "\n\n" + rung.Details;
        return $"## {rung.Rung}\n\n{body}";
    }

    private static string Cut(string text) => WholeLines.Fit(text.Split('\n'), MaxBytes, TruncatedMarker).Text;
}
