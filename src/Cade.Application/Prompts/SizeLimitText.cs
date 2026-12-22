using System.Globalization;
using Cade.Application.Verification;
using Cade.Application.Verification.Changes;

namespace Cade.Application.Prompts;

// The agent and the reviewer must count as SizeLimitRung does, so a new counting rule there needs its line here.
public static class SizeLimitText
{
    public const string Placeholder = "size_limit";

    public static string For(VerificationRules rules)
    {
        var limit = rules.SizeLimit;
        var testFiles = Listed(rules.TestFiles);
        return string.Create(
            CultureInfo.InvariantCulture,
            $"""
            - At most {limit.ProductionFiles} production files with {limit.ProductionLines} changed lines in total.
            - At most {limit.TestFiles} test files with {limit.TestLines} changed lines in total.
            - A file is a test file when its path matches one of these patterns, helpers and mocks included: {testFiles}.
            - Every other file is a production file, documentation included.
            - Added and removed lines both count.
            - These paths do not count: {Listed(limit.Ignored)}.
            """);
    }

    private static string Listed(IReadOnlyList<PathGlob> globs) => globs.Count == 0 ? "none" : string.Join(", ", globs);
}
