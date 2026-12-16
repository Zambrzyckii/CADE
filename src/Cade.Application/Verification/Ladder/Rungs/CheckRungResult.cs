using System.Globalization;
using Cade.Application.Verification.Checks;

namespace Cade.Application.Verification.Ladder.Rungs;

internal static class CheckRungResult
{
    public static RungResult From(string rung, IReadOnlyList<CheckResult> checks)
    {
        var failed = checks.Where(check => check.Status != CheckStatus.Passed).ToArray();
        if (failed.Length == 0)
        {
            return new RungResult(rung, RungStatus.Passed, "passed: " + string.Join(", ", checks.Select(check => check.Name)), null, []);
        }

        var summary = "failed: " + string.Join(", ", failed.Select(Describe));
        var details = string.Join("\n\n", failed.Select(check => $"### {check.Name}\n{Tail(check.Output)}"));
        return new RungResult(rung, RungStatus.Failed, summary, details, []);
    }

    private static string Describe(CheckResult check) =>
        check.Status == CheckStatus.TimedOut
            ? $"{check.Name} (timed out)"
            : check.ExitCode is { } code
                ? string.Create(CultureInfo.InvariantCulture, $"{check.Name} (exit {code})")
                : $"{check.Name} (no exit code)";

    private static string Tail(string output)
    {
        var tail = new OutputTail(ProjectVerifiersRung.MaxOutputBytesPerCheck);
        foreach (var line in output.Split('\n'))
        {
            tail.Add(line);
        }

        return tail.ToString();
    }
}
