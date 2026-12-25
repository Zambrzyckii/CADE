using System.Diagnostics.CodeAnalysis;
using System.Globalization;
using Cade.Domain.Errors;
using Cade.Domain.Tasks;

namespace Cade.Application.Verification.Ladder;

public static class PendingScenarios
{
    public const int MaxScenarioLength = 200;

    private const char Separator = ' ';
    private const char CommentMarker = '#';

    /// <summary>
    /// Null text is a missing file and has no lines.
    /// Throws InvalidInputException for a broken rule, naming the source with the line, or the scenario that is listed twice.
    /// </summary>
    public static IReadOnlyList<PendingScenario> Parse(string? text, string source) =>
        TryParse(text, source, out var scenarios, out var problem) ? scenarios : throw new InvalidInputException(problem);

    /// <summary>
    /// For a file the agent wrote, so a broken rule is the problem and not an exception.
    /// The problem has the text that <see cref="Parse"/> throws, and null text is a missing file with no lines.
    /// </summary>
    public static bool TryParse(
        string? text,
        string source,
        [NotNullWhen(true)] out IReadOnlyList<PendingScenario>? scenarios,
        [NotNullWhen(false)] out string? problem)
    {
        scenarios = null;
        problem = null;
        var found = new List<PendingScenario>();
        if (text is null)
        {
            scenarios = found;
            return true;
        }

        var seen = new HashSet<string>(StringComparer.Ordinal);
        var lines = text.Split('\n');
        for (var index = 0; index < lines.Length; index++)
        {
            var line = lines[index].TrimEnd('\r');
            if (line.Trim().Length == 0 || line[0] == CommentMarker)
            {
                continue;
            }

            if (!TryParseLine(line, source, index + 1, out var scenario, out problem))
            {
                return false;
            }

            if (!seen.Add(scenario.Scenario))
            {
                problem = $"{source} lists scenario '{scenario.Scenario}' twice.";
                return false;
            }

            found.Add(scenario);
        }

        scenarios = found;
        return true;
    }

    private static bool TryParseLine(
        string line,
        string source,
        int number,
        [NotNullWhen(true)] out PendingScenario? scenario,
        [NotNullWhen(false)] out string? problem)
    {
        scenario = null;
        problem = null;
        var separator = line.IndexOf(Separator);
        if (separator < 0)
        {
            problem = Invalid(source, number, "it must be a task id, one space and a scenario name");
            return false;
        }

        if (!TaskId.TryParse(line[..separator], out var task, out _))
        {
            problem = Invalid(source, number, "the task id must be lowercase words joined by '-'");
            return false;
        }

        var name = line[(separator + 1)..];
        if (name.Length is 0 or > MaxScenarioLength)
        {
            problem = Invalid(
                source, number,
                string.Create(CultureInfo.InvariantCulture, $"the scenario name must have 1 to {MaxScenarioLength} characters"));
            return false;
        }

        if (!name.All(IsNameCharacter))
        {
            problem = Invalid(source, number, "the scenario name may hold only ASCII letters, digits, '_' and '.'");
            return false;
        }

        scenario = new PendingScenario(task, name);
        return true;
    }

    private static bool IsNameCharacter(char c) =>
        c is >= 'a' and <= 'z' or >= 'A' and <= 'Z' or >= '0' and <= '9' or '_' or '.';

    private static string Invalid(string source, int number, string rule) =>
        string.Create(CultureInfo.InvariantCulture, $"{source} line {number} is invalid, {rule}.");
}
