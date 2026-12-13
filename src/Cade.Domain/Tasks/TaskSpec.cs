using Cade.Domain.Errors;

namespace Cade.Domain.Tasks;

public sealed record TaskSpec(
    TaskId Id, TaskTitle Title, string Body, TaskKind Kind, TaskId? Parent, IReadOnlyList<TaskId> DependsOn)
{
    private const string TitleMarker = "# ";
    private const string HeadingMarker = "## ";
    private const string KindHeading = "## Kind";
    private const string ParentHeading = "## Parent";
    private const string DependsOnHeading = "## Depends on";
    private const string DependencyMarker = "- ";

    private static readonly string[] RequiredHeadings = ["## Goal", "## Acceptance criteria", KindHeading];

    public static TaskSpec Parse(TaskId id, string markdown, string source)
    {
        var lines = markdown.Split('\n').Select(l => l.TrimEnd('\r')).ToArray();
        if (!lines[0].StartsWith(TitleMarker, StringComparison.Ordinal))
        {
            throw Invalid(source, "the first line must be '# <Title>'");
        }

        if (!TaskTitle.TryParse(lines[0][TitleMarker.Length..], out var title, out var rule))
        {
            throw Invalid(source, rule);
        }

        foreach (var heading in RequiredHeadings)
        {
            if (IndexOfHeading(lines, heading) < 0)
            {
                throw Invalid(source, $"the file must contain a line '{heading}'");
            }
        }

        var kind = ParseKind(SectionLines(lines, KindHeading)?.FirstOrDefault() ?? string.Empty, source);
        var parent = ParseParent(SectionLines(lines, ParentHeading), source);
        var dependsOn = ParseDependsOn(id, parent, SectionLines(lines, DependsOnHeading) ?? [], source);

        return new TaskSpec(id, title, markdown, kind, parent, dependsOn);
    }

    private static TaskKind ParseKind(string value, string source) => value switch
    {
        "spec" => TaskKind.Spec,
        "feature" => TaskKind.Feature,
        "fix" => TaskKind.Fix,
        "chore" => TaskKind.Chore,
        _ => throw Invalid(source, "the kind must be one of spec, feature, fix, chore"),
    };

    private static TaskId? ParseParent(List<string>? section, string source)
    {
        if (section is null)
        {
            return null;
        }

        return TaskId.TryParse(section.FirstOrDefault() ?? string.Empty, out var parent)
            ? parent
            : throw Invalid(source, "the parent must be a task id");
    }

    private static List<TaskId> ParseDependsOn(TaskId self, TaskId? parent, IReadOnlyList<string> section, string source)
    {
        var dependencies = new List<TaskId>();
        foreach (var line in section)
        {
            if (!line.StartsWith(DependencyMarker, StringComparison.Ordinal)
                || !TaskId.TryParse(line[DependencyMarker.Length..], out var dependency))
            {
                throw Invalid(source, "each dependency must be a line '- <task id>'");
            }

            if (dependencies.Contains(dependency))
            {
                throw Invalid(source, $"dependency '{dependency}' is listed twice");
            }

            if (dependency == self)
            {
                throw Invalid(source, "a task cannot depend on itself");
            }

            if (dependency == parent)
            {
                throw Invalid(source, "the parent cannot be a dependency");
            }

            dependencies.Add(dependency);
        }

        return dependencies;
    }

    private static int IndexOfHeading(string[] lines, string heading) =>
        Array.FindIndex(lines, line => string.Equals(line.TrimEnd(), heading, StringComparison.OrdinalIgnoreCase));

    private static List<string>? SectionLines(string[] lines, string heading)
    {
        var start = IndexOfHeading(lines, heading);
        if (start < 0)
        {
            return null;
        }

        return lines
            .Skip(start + 1)
            .TakeWhile(line => !line.StartsWith(HeadingMarker, StringComparison.Ordinal))
            .Select(line => line.Trim())
            .Where(line => line.Length > 0)
            .ToList();
    }

    private static InvalidInputException Invalid(string source, string rule) =>
        new($"{source} is invalid, {rule}.");
}
