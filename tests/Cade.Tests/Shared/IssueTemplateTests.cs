using Cade.Domain.Tasks;
using Cade.Tests.Support;

namespace Cade.Tests.Shared;

public sealed class IssueTemplateTests
{
    private static readonly string TemplatesRoot = Path.Combine(RepositoryRoot.Path, "harness", "templates");

    private static string[] FormLines => File.ReadAllLines(Path.Combine(TemplatesRoot, "ISSUE_TEMPLATE", "cade-task.yml"));

    private static string[] PullRequestLines => File.ReadAllLines(Path.Combine(TemplatesRoot, "pull_request_template.md"));

    [Fact]
    public void Form_fields_are_the_task_sections()
    {
        Assert.Equal(
            ["Goal", "Acceptance criteria", "Kind", "Area", "Out of scope", "Parent", "Depends on"],
            Labels(FormLines));
    }

    [Fact]
    public void Kind_options_are_the_task_kinds()
    {
        var lines = FormLines.Select(l => l.Trim()).ToArray();
        var options = lines
            .SkipWhile(l => l != "options:")
            .Skip(1)
            .TakeWhile(l => l.StartsWith("- ", StringComparison.Ordinal))
            .Select(l => l[2..])
            .ToArray();

        Assert.Equal(Enum.GetValues<TaskKind>().Select(k => k.ToString().ToLowerInvariant()), options);
    }

    [Fact]
    public void Required_fields_are_goal_criteria_and_kind()
    {
        var blocks = new List<List<string>>();
        foreach (var line in FormLines.Select(l => l.Trim()))
        {
            if (line.StartsWith("- type:", StringComparison.Ordinal))
            {
                blocks.Add([]);
            }

            blocks.LastOrDefault()?.Add(line);
        }

        var required = blocks.Where(b => b.Contains("required: true")).Select(b => Labels(b)[0]);

        Assert.Equal(["Goal", "Acceptance criteria", "Kind"], required);
    }

    [Fact]
    public void Form_applies_no_label()
    {
        Assert.DoesNotContain(FormLines, l => l.TrimStart().StartsWith("labels:", StringComparison.Ordinal));
        Assert.DoesNotContain(FormLines, l => l.TrimStart().StartsWith("title:", StringComparison.Ordinal));
    }

    [Fact]
    public void Text_values_holding_a_hash_are_quoted()
    {
        var values = FormLines
            .Select(l => l.Trim())
            .Where(l => l.StartsWith("description:", StringComparison.Ordinal)
                || l.StartsWith("placeholder:", StringComparison.Ordinal))
            .Select(l => l[(l.IndexOf(':', StringComparison.Ordinal) + 1)..].Trim())
            .ToArray();

        Assert.NotEmpty(values);
        Assert.DoesNotContain(
            values,
            v => !v.StartsWith('\'') && !v.StartsWith('"') && v.Contains(" #", StringComparison.Ordinal));
    }

    [Fact]
    public void Rendered_form_parses_as_an_issue_task()
    {
        var answers = new Dictionary<string, string>
        {
            ["Goal"] = "Expose a health module.",
            ["Acceptance criteria"] = "- The module answers.",
            ["Kind"] = "feature",
            ["Area"] = TaskSpec.NoResponse,
            ["Out of scope"] = TaskSpec.NoResponse,
            ["Parent"] = TaskSpec.NoResponse,
            ["Depends on"] = "- #4",
        };
        var body = string.Join("\n\n", Labels(FormLines).Select(label => $"### {label}\n\n{answers[label]}"));

        var spec = TaskSpec.Parse(IssueTaskIds.For("sample", 9), "# Add the health module now\n\n" + body, "issue");

        Assert.Equal(TaskKind.Feature, spec.Kind);
        Assert.Null(spec.Parent);
        Assert.Equal([IssueTaskIds.For("sample", 4)], spec.DependsOn);
    }

    [Fact]
    public void Pull_request_template_has_the_three_sections()
    {
        var lines = PullRequestLines;

        Assert.Equal(
            ["## Task", "## What changed", "## Evidence"],
            lines.Where(l => l.StartsWith("## ", StringComparison.Ordinal)));
        Assert.Contains(lines, l => l.Contains("Closes #", StringComparison.Ordinal));
    }

    private static string[] Labels(IEnumerable<string> lines) =>
        lines
            .Select(l => l.Trim())
            .Where(l => l.StartsWith("label: ", StringComparison.Ordinal))
            .Select(l => l["label: ".Length..])
            .ToArray();
}
