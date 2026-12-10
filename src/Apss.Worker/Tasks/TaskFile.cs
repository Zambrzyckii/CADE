using System.Text.RegularExpressions;

namespace Apss.Worker.Tasks;

public sealed partial record TaskFile(string Id, string Title, string Body)
{
    private const int MinTitleWords = 3;
    private const int MaxTitleWords = 8;

    public static TaskFile Load(string path)
    {
        var fileName = Path.GetFileName(path);
        var id = fileName.EndsWith(".md", StringComparison.Ordinal) ? fileName[..^3] : fileName;
        if (!IdPattern().IsMatch(id))
        {
            throw Invalid(path, $"the file name '{fileName}' must be lowercase words joined by '-' and end with .md");
        }

        var body = File.ReadAllText(path);
        var lines = body.Split('\n').Select(l => l.TrimEnd('\r')).ToArray();
        if (!lines[0].StartsWith("# ", StringComparison.Ordinal))
        {
            throw Invalid(path, "the first line must be '# <Title>'");
        }

        var title = lines[0][2..];
        var words = title.Split(' ');
        if (words.Length is < MinTitleWords or > MaxTitleWords || words.Any(w => w.Length == 0))
        {
            throw Invalid(path, $"the title must have {MinTitleWords} to {MaxTitleWords} words separated by single spaces");
        }

        if (!char.IsUpper(title[0]))
        {
            throw Invalid(path, "the title must start with an uppercase letter");
        }

        if (title.EndsWith('.'))
        {
            throw Invalid(path, "the title must not end with a period");
        }

        foreach (var heading in new[] { "## Goal", "## Acceptance criteria" })
        {
            if (!lines.Contains(heading))
            {
                throw Invalid(path, $"the file must contain a line '{heading}'");
            }
        }

        return new TaskFile(id, title, body);
    }

    private static InvalidOperationException Invalid(string path, string rule) =>
        new($"Task file '{path}' is invalid, {rule}.");

    [GeneratedRegex("^[a-z0-9]+(-[a-z0-9]+)*$")]
    private static partial Regex IdPattern();
}
