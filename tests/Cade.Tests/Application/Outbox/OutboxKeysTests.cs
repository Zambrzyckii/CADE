using Cade.Application.Delivery;
using Cade.Application.Intake;
using Cade.Application.Intake.Commands;
using Cade.Application.Intake.Labels;
using Cade.Application.Intake.PostedComments;
using Cade.Application.Outbox;
using Cade.Application.Tasks;
using Cade.Application.Tasks.Stages;
using Cade.Domain.Repositories;
using Cade.Domain.Repositories.Items;
using Cade.Domain.Tasks;

namespace Cade.Tests.Application.Outbox;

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
            OutboxKeys.For(new TaskKey(42), 2, OutboxActionType.PostComment, OutboxPurpose.For("needs-human")));
    }

    [Theory]
    [InlineData("a/b")]
    [InlineData("Upper")]
    [InlineData("")]
    public void Purpose_that_breaks_the_grammar_is_rejected(string kind)
    {
        Assert.Throws<ArgumentException>(() => OutboxPurpose.For(kind));
    }

    [Fact]
    public void Issue_key_names_the_issue_row()
    {
        Assert.Equal(
            "issue/7/post_comment/no-project",
            OutboxKeys.ForIssue(new IssueKey(7), OutboxActionType.PostComment, OutboxPurpose.For("no-project")));
    }

    [Fact]
    public void An_item_key_names_the_repository_in_lower_case()
    {
        var item = new RepositoryItemId(RepositoryId.Parse("Acme/Widgets"), new IssueNumber(7));

        Assert.Equal(
            "item/acme/widgets/7/close_issue_silently/form-x",
            OutboxKeys.ForItem(item, OutboxActionType.CloseIssueSilently, OutboxPurpose.For("form-x")));
    }

    [Fact]
    public void Purpose_keys_are_unchanged()
    {
        var task = new TaskKey(42);
        var issue = new IssueKey(7);
        var since = new DateTimeOffset(2026, 12, 14, 10, 0, 0, 900, TimeSpan.FromHours(1));
        const long commentId = 3_000_000_123L;

        Assert.Equal(
            "task/42/attempt/3/post_comment/failure-report-1797238800",
            OutboxKeys.For(task, 3, OutboxActionType.PostComment, FailureComment.PurposeFor(since)));
        Assert.Equal(
            "task/42/attempt/3/add_labels/restore-1797238800",
            OutboxKeys.For(task, 3, OutboxActionType.AddLabels, LabelRepair.Purpose("restore", since)));
        Assert.Equal(
            "task/42/attempt/3/remove_labels/clear-1797238800",
            OutboxKeys.For(task, 3, OutboxActionType.RemoveLabels, LabelRepair.Purpose("clear", since)));
        Assert.Equal(
            "task/42/attempt/3/add_labels/restore-pr-1797238800",
            OutboxKeys.For(task, 3, OutboxActionType.AddLabels, LabelRepair.Purpose("restore-pr", since)));
        Assert.Equal(
            "task/42/attempt/3/remove_labels/clear-pr-1797238800",
            OutboxKeys.For(task, 3, OutboxActionType.RemoveLabels, LabelRepair.Purpose("clear-pr", since)));
        Assert.Equal(
            "issue/7/post_comment/needs-spec-353c058fc651",
            OutboxKeys.ForIssue(
                issue, OutboxActionType.PostComment, ReadinessComment.PurposeFor(["the first problem", "the second problem"])));
        Assert.Equal(
            "task/42/attempt/3/remove_labels/command-3000000123",
            OutboxKeys.For(task, 3, OutboxActionType.RemoveLabels, OwnerCommands.CommandPurpose("command", commentId)));
        Assert.Equal(
            "issue/7/post_comment/ignored-3000000123",
            OutboxKeys.ForIssue(issue, OutboxActionType.PostComment, OwnerCommands.CommandPurpose("ignored", commentId)));
        Assert.Equal(
            "task/42/attempt/3/remove_labels/finished",
            OutboxKeys.For(task, 3, OutboxActionType.RemoveLabels, MergeObserver.FinishedPurpose));
        Assert.Equal(
            "issue/7/post_comment/no-project",
            OutboxKeys.ForIssue(issue, OutboxActionType.PostComment, IssueIngest.NoProjectPurpose));
        Assert.Equal(
            "issue/7/remove_labels/ready",
            OutboxKeys.ForIssue(issue, OutboxActionType.RemoveLabels, IssueIngest.ReadyPurpose));
        Assert.Equal(
            "task/42/attempt/3/remove_labels/clear-needs-spec",
            OutboxKeys.For(task, 3, OutboxActionType.RemoveLabels, LabelRepairs.ClearNeedsSpecPurpose));
        Assert.Equal(
            "task/42/attempt/3/add_labels/gate",
            OutboxKeys.For(task, 3, OutboxActionType.AddLabels, DeliveryActions.GatePurpose));
        Assert.Equal(
            "task/42/attempt/3/add_labels/workflow-hold",
            OutboxKeys.For(task, 3, OutboxActionType.AddLabels, GatedStage.HoldPurpose));
        Assert.Equal(
            "task/42/attempt/3/post_comment/question",
            OutboxKeys.For(task, 3, OutboxActionType.PostComment, RunningStage.QuestionPurpose));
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
