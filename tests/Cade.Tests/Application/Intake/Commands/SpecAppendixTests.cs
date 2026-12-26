using Cade.Application.Intake.Commands;
using Cade.Domain.Tasks;

namespace Cade.Tests.Application.Intake.Commands;

public sealed class SpecAppendixTests
{
    private const string Spec =
        "# Add the sample feature\n\n## Goal\nChange it.\n\n## Acceptance criteria\n- Done.\n\n## Kind\nchore\n\n## Depends on\n- sample-issue-3";

    private static readonly TaskId Id = IssueTaskIds.For("sample", 5);

    [Fact]
    public void Answer_quotes_question_and_answer()
    {
        var text = SpecAppendix.ForAnswer("Which API?\nThe old one or the new one?", "The new one.\n\nThanks.", 77);

        Assert.Equal(
            "\n## Question from the agent\n> Which API?\n> The old one or the new one?\n\n" +
            "## Answer from the owner (comment 77)\n> The new one.\n> \n> Thanks.\n",
            text);
    }

    [Fact]
    public void Quoted_heading_cannot_open_a_section()
    {
        var appended = Spec + SpecAppendix.ForAnswer("## Kind\r\nfix", "## Depends on\n- x\n### Goal\n", 8);

        Assert.Empty(TaskSpec.Problems(Id, appended));
        var original = TaskSpec.Parse(Id, Spec, Id.Value);
        var changed = TaskSpec.Parse(Id, appended, Id.Value);
        Assert.Equal(original.Kind, changed.Kind);
        Assert.Equal(original.DependsOn, changed.DependsOn);
        Assert.All(
            SpecAppendix.ForAnswer("## Kind\r\nfix", "## Depends on\n- x\n### Goal\n", 8).Split('\n')
                .Where(line => line.Length > 0 && !line.StartsWith("## ", StringComparison.Ordinal)),
            line => Assert.StartsWith("> ", line, StringComparison.Ordinal));
    }

    [Fact]
    public void Retry_and_fix_text_cannot_open_a_section_either()
    {
        var appended = Spec + SpecAppendix.ForRetry("## Kind\nfix", 1) + SpecAppendix.ForFix("### Depends on\n- x", 2);

        Assert.Empty(TaskSpec.Problems(Id, appended));
        Assert.Equal(TaskKind.Chore, TaskSpec.Parse(Id, appended, Id.Value).Kind);
        Assert.Equal([TaskId.Parse("sample-issue-3")], TaskSpec.Parse(Id, appended, Id.Value).DependsOn);
    }

    [Fact]
    public void Empty_retry_hint_adds_nothing()
    {
        Assert.Equal("", SpecAppendix.ForRetry("", 5));
    }

    [Fact]
    public void Headings_name_the_comment()
    {
        Assert.Equal(
            "\n## Retry hint from the owner (comment 12)\n> use the new API\n", SpecAppendix.ForRetry("use the new API", 12));
        Assert.Equal("\n## Changes requested by the owner (comment 13)\n> shorten it\n", SpecAppendix.ForFix("shorten it", 13));
        Assert.Contains(
            "## Answer from the owner (comment 14)\n", SpecAppendix.ForAnswer("q", "a", 14), StringComparison.Ordinal);
    }

    [Fact]
    public void Text_without_a_trailing_newline_still_starts_a_new_line()
    {
        Assert.StartsWith("\n## ", SpecAppendix.ForFix("x", 1), StringComparison.Ordinal);
    }
}
