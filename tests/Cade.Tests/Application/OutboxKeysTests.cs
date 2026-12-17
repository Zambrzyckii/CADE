using Cade.Application.Outbox;
using Cade.Domain.Tasks;

namespace Cade.Tests.Application;

public sealed class OutboxKeysTests
{
    [Fact]
    public void Key_has_task_attempt_and_type()
    {
        Assert.Equal("task/42/attempt/1/push_branch", OutboxKeys.For(new TaskKey(42), 1, OutboxActionType.PushBranch));
    }

    [Fact]
    public void Key_with_purpose_appends_it()
    {
        Assert.Equal(
            "task/42/attempt/2/post_comment/needs-human",
            OutboxKeys.For(new TaskKey(42), 2, OutboxActionType.PostComment, "needs-human"));
    }

    [Theory]
    [InlineData("a/b")]
    [InlineData("Upper")]
    [InlineData("")]
    public void Invalid_purpose_is_rejected(string purpose)
    {
        Assert.Throws<ArgumentException>(() => OutboxKeys.For(new TaskKey(42), 1, OutboxActionType.PostComment, purpose));
    }

    [Fact]
    public void Issue_key_names_the_issue_row()
    {
        Assert.Equal(
            "issue/7/post_comment/no-project", OutboxKeys.ForIssue(new IssueKey(7), OutboxActionType.PostComment, "no-project"));
    }

    [Fact]
    public void Issue_key_needs_a_purpose()
    {
        Assert.Throws<ArgumentException>(() => OutboxKeys.ForIssue(new IssueKey(7), OutboxActionType.AddLabels, ""));
    }

    [Fact]
    public void Comment_marker_extends_the_cade_marker()
    {
        const string key = "task/42/attempt/1/post_comment";

        var marker = OutboxMarker.ForKey(key);

        Assert.Equal("<!-- cade key=" + key + " -->", marker);
        Assert.StartsWith(OutboxMarker.Prefix, marker);
    }
}
