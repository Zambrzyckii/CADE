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

    private static readonly string[] HeadingMarkers = ["## ", "### "];
    private static readonly string[] KnownSections = [Goal, AcceptanceCriteria, KindName, ParentName, DependsOnName];
    private static readonly string[] RequiredSections = [Goal, AcceptanceCriteria, KindName];
    private static readonly string[] NonEmptySections = [Goal, AcceptanceCriteria];

    public static IReadOnlyList<string> Problems(TaskId id, string markdown) =>
        Read(id, markdown) is InvalidReading invalid ? invalid.Problems : [];

    public static TaskSpec Parse(TaskId id, string markdown, string source) => Read(id, markdown) switch
    {
        ValidReading valid => new TaskSpec(
            Id: id,
            Title: valid.Title,
            Body: markdown,
            Kind: valid.Kind,
            Parent: valid.Parent,
            DependsOn: valid.DependsOn),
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

    private static Sections ReadSections(string[] lines)
    {
        var sections = new Sections();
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

            current = sections.AddOccurrence(name);
        }

        sections.TreatNoResponseAsEmpty();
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

    private static void CheckStructure(Sections sections, ReadingDraft reading)
    {
        foreach (var name in RequiredSections.Where(name => sections.Occurrences(name) == 0))
        {
            reading.Problems.Add($"the task needs a section '{name}' with the heading '## {name}' or '### {name}'");
        }

        foreach (var name in KnownSections.Where(name => sections.Occurrences(name) > 1))
        {
            reading.Problems.Add($"the section '{name}' appears more than once");
        }

        foreach (var name in NonEmptySections.Where(name => sections.FirstOccurrence(name) is { Count: 0 }))
        {
            reading.Problems.Add($"the section '{name}' must not be empty");
        }
    }

    private static void ReadKind(Sections sections, ReadingDraft reading)
    {
        if (sections.Occurrences(KindName) == 0)
        {
            return;
        }

        if (sections.FirstLine(KindName) is not { } name || !TaskKindNames.TryParse(name, out var kind))
        {
            reading.Problems.Add("the kind must be one of spec, feature, fix, chore, epic");
            return;
        }

        reading.Kind = kind;
    }

    /// <summary>
    /// The dependency marker in front of an issue reference is stripped even without an issue project.
    /// The '#' then breaks the task id rule, so <see cref="ParseReference"/> refuses the stripped text.
    /// </summary>
    private static void ReadParent(Sections sections, string? issueProject, ReadingDraft reading)
    {
        if (sections.FirstLine(ParentName) is not { } value)
        {
            return;
        }

        var text = value.StartsWith(DependencyMarker + IssueReferenceMarker, StringComparison.Ordinal)
            ? value[DependencyMarker.Length..]
            : value;
        var reference = ParseReference(text: text, issueProject: issueProject);

        if (reference is null)
        {
            reading.Problems.Add(issueProject is null
                ? "the parent must be a task id"
                : "the parent must be '#<number>', '- #<number>' or a task id");
            return;
        }

        reading.Parent = reference;
    }

    private static TaskId? ParseReference(string text, string? issueProject)
    {
        if (issueProject is not null && text.StartsWith(IssueReferenceMarker, StringComparison.Ordinal))
        {
            var digits = text[IssueReferenceMarker.Length..];
            return digits.Length is > 0 and <= IssueTaskIds.MaxNumberDigits
                && digits[0] != '0'
                && digits.All(char.IsAsciiDigit)
                    ? IssueTaskIds.For(issueProject, int.Parse(digits, NumberStyles.None, CultureInfo.InvariantCulture))
                    : null;
        }

        return TaskId.TryParse(text, out var id, out _) ? id : null;
    }

    /// <summary>
    /// Every line is parsed before any is checked, so a malformed line is reported before the other dependency problems.
    /// </summary>
    private static void ReadDependsOn(TaskId self, Sections sections, string? issueProject, ReadingDraft reading)
    {
        if (sections.FirstOccurrence(DependsOnName) is not { } lines)
        {
            return;
        }

        var references = lines.Select(line => ParseDependency(line: line, issueProject: issueProject)).ToList();
        var firstOwn = reading.Problems.Count;
        if (references.Contains(null))
        {
            reading.Problems.Add(issueProject is null
                ? "each dependency must be a line '- <task id>'"
                : "each dependency must be a line '- #<number>' or '- <task id>'");
        }

        var dependencies = new List<TaskId>();
        foreach (var dependency in references.OfType<TaskId>())
        {
            var problem = dependencies.Contains(dependency) ? $"dependency '{dependency}' is listed twice"
                : dependency == self ? "a task cannot depend on itself"
                : dependency == reading.Parent ? "the parent cannot be a dependency"
                : null;
            if (problem is null)
            {
                dependencies.Add(dependency);
            }
            else if (reading.Problems.IndexOf(problem, firstOwn) < 0)
            {
                reading.Problems.Add(problem);
            }
        }

        reading.DependsOn = dependencies;
    }

    private static TaskId? ParseDependency(string line, string? issueProject) =>
        line.StartsWith(DependencyMarker, StringComparison.Ordinal)
            ? ParseReference(text: line[DependencyMarker.Length..], issueProject: issueProject)
            : null;

    private sealed class Sections
    {
        private readonly Dictionary<string, List<List<string>>> _occurrences = new(StringComparer.Ordinal);

        public List<string> AddOccurrence(string name)
        {
            if (!_occurrences.TryGetValue(name, out var found))
            {
                found = [];
                _occurrences[name] = found;
            }

            List<string> lines = [];
            found.Add(lines);
            return lines;
        }

        /// <summary>A GitHub issue form writes <see cref="NoResponse"/> into a field left empty.</summary>
        public void TreatNoResponseAsEmpty()
        {
            foreach (var lines in _occurrences.Values.SelectMany(found => found))
            {
                if (lines.TrueForAll(line => line == NoResponse))
                {
                    lines.Clear();
                }
            }
        }

        public int Occurrences(string name) => _occurrences.TryGetValue(name, out var found) ? found.Count : 0;

        public List<string>? FirstOccurrence(string name) =>
            _occurrences.TryGetValue(name, out var found) ? found[0] : null;

        public string? FirstLine(string name) => FirstOccurrence(name)?.FirstOrDefault();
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
