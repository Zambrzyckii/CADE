using System.Globalization;
using Cade.Domain.Errors;
using Cade.Domain.Tasks;

namespace Cade.Application.Verification.Ladder;

public static class PendingScenarios
{
    public const int MaxScenarioLength = 200;

    private const char Separator = ' ';
    private const char CommentMarker = '#';

    // Null text is a missing file and has no lines. A broken rule throws InvalidInputException
    // "<source> line <n> is invalid, <rule>." or "<source> lists scenario '<name>' twice."
    public static IReadOnlyList<PendingScenario> Parse(string? text, string source)
    {
        var scenarios = new List<PendingScenario>();
        if (text is null)
        {
            return scenarios;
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

            var scenario = ParseLine(line, source, index + 1);
            if (!seen.Add(scenario.Scenario))
            {
                throw new InvalidInputException($"{source} lists scenario '{scenario.Scenario}' twice.");
            }

            scenarios.Add(scenario);
        }

        return scenarios;
    }

    private static PendingScenario ParseLine(string line, string source, int number)
    {
        var separator = line.IndexOf(Separator);
        if (separator < 0)
        {
            throw Invalid(source, number, "it must be a task id, one space and a scenario name");
        }

        if (!TaskId.TryParse(line[..separator], out var task))
        {
            throw Invalid(source, number, "the task id must be lowercase words joined by '-'");
        }

        var name = line[(separator + 1)..];
        if (name.Length is 0 or > MaxScenarioLength)
        {
            throw Invalid(
                source, number, string.Create(CultureInfo.InvariantCulture, $"the scenario name must have 1 to {MaxScenarioLength} characters"));
        }

        return name.All(IsNameCharacter)
            ? new PendingScenario(task, name)
            : throw Invalid(source, number, "the scenario name may hold only ASCII letters, digits, '_' and '.'");
    }

    private static bool IsNameCharacter(char c) =>
        c is >= 'a' and <= 'z' or >= 'A' and <= 'Z' or >= '0' and <= '9' or '_' or '.';

    private static InvalidInputException Invalid(string source, int number, string rule) =>
        new(string.Create(CultureInfo.InvariantCulture, $"{source} line {number} is invalid, {rule}."));
}
