using System.Globalization;
using Cade.Domain.Errors;

namespace Cade.Domain.Tasks;

public sealed record TaskSpec(
    TaskId Id, TaskTitle Title, string Body, TaskKind Kind, TaskId? Parent, IReadOnlyList<TaskId> DependsOn)
{
    public const string NoResponse = "_No response_";

    private const string TitleMarker = "# ";
    private const string DependencyMarker = "- ";
    private const string IssueReferenceMarker = "#";
    private const string Goal = "Goal";
    private const string AcceptanceCriteria = "Acceptance criteria";
    private const string KindName = "Kind";
    private const string ParentName = "Parent";
    private const string DependsOnName = "Depends on";
    private const int MaxReferenceDigits = 9;

    private static readonly string[] HeadingMarkers = ["## ", "### "];
    private static readonly string[] KnownSections = [Goal, AcceptanceCriteria, KindName, ParentName, DependsOnName];
    private static readonly string[] RequiredSections = [Goal, AcceptanceCriteria, KindName];
    private static readonly string[] NonEmptySections = [Goal, AcceptanceCriteria];

    public static IReadOnlyList<string> Problems(TaskId id, string markdown) =>
        Read(id, markdown) is InvalidReading invalid ? invalid.Problems : [];

    public static TaskSpec Parse(TaskId id, string markdown, string source) => Read(id, markdown) switch
    {
        ValidReading valid => new TaskSpec(id, valid.Title, markdown, valid.Kind, valid.Parent, valid.DependsOn),
        InvalidReading invalid => throw new InvalidInputException($"{source} is invalid, {invalid.Problems[0]}."),
        var other => throw new InvalidOperationException($"Unknown task spec reading {other.GetType().Name}."),
    };

    private static Reading Read(TaskId id, string markdown)
    {
        var lines = markdown.Split('\n').Select(l => l.TrimEnd('\r')).ToArray();
        var sections = ReadSections(lines);
        var issueProject = IssueTaskIds.TryRead(id, out var project, out _) ? project : null;
        var reading = new ReadingDraft();

        ReadTitle(lines[0], reading);
        CheckStructure(sections, reading);
        ReadKind(sections, reading);
        ReadParent(sections, issueProject, reading);
        ReadDependsOn(id, sections, issueProject, reading);
        if (reading.Problems.Count > 0)
        {
            return new InvalidReading(reading.Problems);
        }

        var title = reading.Title ?? throw new InvalidOperationException("A task spec without problems has a title.");
        return new ValidReading(title, reading.Kind, reading.Parent, reading.DependsOn);
    }

    private static void ReadTitle(string firstLine, ReadingDraft reading)
    {
        if (!firstLine.StartsWith(TitleMarker, StringComparison.Ordinal))
        {
            reading.Problems.Add("the first line must be '# <Title>'");
            return;
        }

        if (TaskTitle.TryParse(firstLine[TitleMarker.Length..], out var title, out var rule))
        {
            reading.Title = title;
            return;
        }

        reading.Problems.Add(rule);
    }

    private static void CheckStructure(Dictionary<string, List<List<string>>> sections, ReadingDraft reading)
    {
        foreach (var name in RequiredSections.Where(name => !sections.ContainsKey(name)))
        {
            reading.Problems.Add($"the task needs a section '{name}' with the heading '## {name}' or '### {name}'");
        }

        foreach (var name in KnownSections.Where(name => sections.TryGetValue(name, out var found) && found.Count > 1))
        {
            reading.Problems.Add($"the section '{name}' appears more than once");
        }

        foreach (var name in NonEmptySections.Where(name => sections.TryGetValue(name, out var found) && found[0].Count == 0))
        {
            reading.Problems.Add($"the section '{name}' must not be empty");
        }
    }

    private static void ReadKind(Dictionary<string, List<List<string>>> sections, ReadingDraft reading)
    {
        if (!sections.TryGetValue(KindName, out var found))
        {
            return;
        }

        var kind = found[0].FirstOrDefault() switch
        {
            "spec" => TaskKind.Spec,
            "feature" => TaskKind.Feature,
            "fix" => TaskKind.Fix,
            "chore" => TaskKind.Chore,
            _ => (TaskKind?)null,
        };

        if (kind is null)
        {
            reading.Problems.Add("the kind must be one of spec, feature, fix, chore");
            return;
        }

        reading.Kind = kind.Value;
    }

    private static void ReadParent(Dictionary<string, List<List<string>>> sections, string? issueProject, ReadingDraft reading)
    {
        if (!sections.TryGetValue(ParentName, out var found) || found[0].Count == 0)
        {
            return;
        }

        var value = found[0][0];
        var reference = issueProject is not null && value.StartsWith(DependencyMarker + IssueReferenceMarker, StringComparison.Ordinal)
            ? ParseReference(value[DependencyMarker.Length..], issueProject)
            : ParseReference(value, issueProject);

        if (reference is null)
        {
            reading.Problems.Add(issueProject is null
                ? "the parent must be a task id"
                : "the parent must be '#<number>', '- #<number>' or a task id");
            return;
        }

        reading.Parent = reference;
    }

    private static void ReadDependsOn(
        TaskId self, Dictionary<string, List<List<string>>> sections, string? issueProject, ReadingDraft reading)
    {
        if (!sections.TryGetValue(DependsOnName, out var found))
        {
            return;
        }

        var dependencies = new List<TaskId>();
        var problems = new List<string>();
        var malformed = false;
        foreach (var line in found[0])
        {
            var dependency = line.StartsWith(DependencyMarker, StringComparison.Ordinal)
                ? ParseReference(line[DependencyMarker.Length..], issueProject)
                : null;

            if (dependency is null)
            {
                malformed = true;
                continue;
            }

            if (dependencies.Contains(dependency))
            {
                problems.Add($"dependency '{dependency}' is listed twice");
            }
            else if (dependency == self)
            {
                problems.Add("a task cannot depend on itself");
            }
            else if (dependency == reading.Parent)
            {
                problems.Add("the parent cannot be a dependency");
            }
            else
            {
                dependencies.Add(dependency);
            }
        }

        if (malformed)
        {
            reading.Problems.Add(issueProject is null
                ? "each dependency must be a line '- <task id>'"
                : "each dependency must be a line '- #<number>' or '- <task id>'");
        }

        reading.Problems.AddRange(problems.Distinct());
        reading.DependsOn = dependencies;
    }

    private static TaskId? ParseReference(string text, string? issueProject)
    {
        if (issueProject is not null && text.StartsWith(IssueReferenceMarker, StringComparison.Ordinal))
        {
            var digits = text[IssueReferenceMarker.Length..];
            return digits.Length is > 0 and <= MaxReferenceDigits
                && digits[0] != '0'
                && digits.All(char.IsAsciiDigit)
                    ? IssueTaskIds.For(issueProject, int.Parse(digits, NumberStyles.None, CultureInfo.InvariantCulture))
                    : null;
        }

        return TaskId.TryParse(text, out var id) ? id : null;
    }

    private static Dictionary<string, List<List<string>>> ReadSections(string[] lines)
    {
        var sections = new Dictionary<string, List<List<string>>>(StringComparer.Ordinal);
        List<string>? current = null;
        foreach (var line in lines)
        {
            var marker = HeadingMarkers.FirstOrDefault(m => line.StartsWith(m, StringComparison.Ordinal));
            if (marker is null)
            {
                AddContent(current, line);
                continue;
            }

            current = null;
            var name = KnownSections.FirstOrDefault(
                known => string.Equals(line.TrimEnd(), marker + known, StringComparison.OrdinalIgnoreCase));
            if (name is null)
            {
                continue;
            }

            current = [];
            if (!sections.TryGetValue(name, out var found))
            {
                found = [];
                sections[name] = found;
            }

            found.Add(current);
        }

        foreach (var content in sections.Values.SelectMany(found => found))
        {
            if (content.TrueForAll(line => line == NoResponse))
            {
                content.Clear();
            }
        }

        return sections;
    }

    private static void AddContent(List<string>? current, string line)
    {
        var trimmed = line.Trim();
        if (current is not null && trimmed.Length > 0)
        {
            current.Add(trimmed);
        }
    }

    private sealed class ReadingDraft
    {
        public List<string> Problems { get; } = [];

        public TaskTitle? Title { get; set; }

        public TaskKind Kind { get; set; }

        public TaskId? Parent { get; set; }

        public IReadOnlyList<TaskId> DependsOn { get; set; } = [];
    }

    private abstract record Reading;

    private sealed record ValidReading(TaskTitle Title, TaskKind Kind, TaskId? Parent, IReadOnlyList<TaskId> DependsOn) : Reading;

    private sealed record InvalidReading(IReadOnlyList<string> Problems) : Reading;
}
