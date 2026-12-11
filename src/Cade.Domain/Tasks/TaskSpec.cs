using Cade.Domain.Errors;

namespace Cade.Domain.Tasks;

public sealed record TaskSpec(TaskId Id, TaskTitle Title, string Body)
{
    private const string TitleMarker = "# ";

    private static readonly string[] RequiredHeadings = ["## Goal", "## Acceptance criteria"];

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
            if (!lines.Contains(heading))
            {
                throw Invalid(source, $"the file must contain a line '{heading}'");
            }
        }

        return new TaskSpec(id, title, markdown);
    }

    private static InvalidInputException Invalid(string source, string rule) =>
        new($"{source} is invalid, {rule}.");
}
