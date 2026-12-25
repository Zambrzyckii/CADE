using Cade.Domain.Errors;
using Cade.Domain.Tasks;

namespace Cade.Tests.Domain.Tasks;

public sealed class IssueTaskIdsTests
{
    [Fact]
    public void Issue_id_joins_project_and_number()
    {
        Assert.Equal("claushh-issue-12", IssueTaskIds.For("claushh", 12).Value);
    }

    [Fact]
    public void Issue_id_reads_back()
    {
        Assert.True(IssueTaskIds.TryRead(TaskId.Parse("claushh-issue-12"), out var project, out var number));

        Assert.Equal("claushh", project);
        Assert.Equal(12, number);
    }

    [Fact]
    public void Last_marker_wins()
    {
        Assert.True(IssueTaskIds.TryRead(TaskId.Parse("bug-issue-tracker-issue-5"), out var project, out var number));

        Assert.Equal("bug-issue-tracker", project);
        Assert.Equal(5, number);
    }

    [Theory]
    [InlineData("add-health-module")]
    [InlineData("claushh-issue-0")]
    [InlineData("claushh-issue-012")]
    [InlineData("issue-5")]
    [InlineData("claushh-issue-1234567890")]
    public void Other_ids_are_not_issue_ids(string id)
    {
        Assert.False(IssueTaskIds.TryRead(TaskId.Parse(id), out var project, out _));

        Assert.Null(project);
    }

    [Fact]
    public void Invalid_project_or_number_is_invalid_input()
    {
        Assert.Throws<InvalidInputException>(() => IssueTaskIds.For("Claushh", 1));
        Assert.Throws<InvalidInputException>(() => IssueTaskIds.For("claushh", 0));
    }

    [Fact]
    public void Reserved_id_has_a_refusal_message()
    {
        Assert.Equal(
            "Task id 'claushh-issue-3' is reserved for issue tasks.",
            IssueTaskIds.ReservedMessage(TaskId.Parse("claushh-issue-3")));
    }

    [Fact]
    public void Other_id_has_no_refusal_message()
    {
        Assert.Null(IssueTaskIds.ReservedMessage(TaskId.Parse("update-readme-file")));
    }
}
