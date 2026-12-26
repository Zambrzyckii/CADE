using Cade.Application.Delivery.ExternalReview;
using Cade.Application.Outbox;
using Cade.Application.Outbox.Comments;
using Cade.Application.Outbox.Issues;
using Cade.Application.Outbox.Labels;
using Cade.Application.Queue;
using Cade.Domain.Repositories.PullRequests;
using Cade.Domain.Tasks.Lifecycle;

namespace Cade.Application.Tasks.Stages;

public static class ReviewRoundTransitions
{
    public const string NoChange = "external review needed no change";
    public const string NoChangeComment = "CADE read the review on this pull request and changed nothing.";

    /// <summary>A finished pull request gets no label. The merge observer reads it no more, so the label would stay.</summary>
    public static StageResult.Transition NoChangeFor(Attempt attempt, PullRequestState? pullRequest)
    {
        if (pullRequest != PullRequestState.Open)
        {
            return new StageResult.Transition(TaskState.Delivered, NoChange);
        }

        var continued = attempt.Start as AttemptStart.ContinuePullRequest ?? throw Attempt.Missing("continued pull request");
        var (repository, target) = (attempt.Task.Repository, IssueTarget.Issue(continued.Number.Value));
        return new StageResult.Transition(
            TaskState.Delivered,
            NoChange,
            [
                new NewOutboxAction(
                    OutboxActionType.AddLabels,
                    new AddLabelsPayload(repository, target, [WritableLabel.AwaitingOwner]),
                    ReviewRounds.RoundPurpose),
                new NewOutboxAction(
                    OutboxActionType.PostComment,
                    new PostCommentPayload(repository, target, NoChangeComment),
                    ReviewRounds.RoundPurpose),
            ]);
    }
}
