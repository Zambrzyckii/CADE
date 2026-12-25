using Cade.Application.Delivery;
using Cade.Application.Outbox;
using Cade.Application.Queue;
using Cade.Domain.Repositories;
using Cade.Domain.Tasks;

namespace Cade.Application.Tasks.Stages;

public static class ReviewRoundTransitions
{
    public const string NoChange = "external review needed no change";
    public const string NoChangeComment = "CADE read the review on this pull request and changed nothing.";

    /// <summary>
    /// An open pull request is as it was delivered, so the task waits for the owner again with the decision it already has.
    /// A pull request that finished during the run waits for nobody and gets no label.
    /// The merge observer has cleared its label and reads it no more, so a label written now would stay.
    /// </summary>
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
