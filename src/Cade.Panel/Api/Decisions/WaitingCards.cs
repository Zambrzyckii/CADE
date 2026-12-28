using Cade.Application.Panel;
using Cade.Application.Panel.Commands;
using Cade.Domain.Repositories;
using Cade.Domain.Repositories.Items;
using Cade.Domain.Repositories.PullRequests;
using Cade.Domain.Tasks;
using Cade.Domain.Tasks.Lifecycle;
using Cade.Panel.Api.Commands;
using Cade.Panel.Api.ItemActions;
using Cade.Panel.Api.Runs;
using Cade.Panel.Api.Tasks;

namespace Cade.Panel.Api.Decisions;

internal static class WaitingCards
{
    public const string QuestionKind = "question";
    public const string FailureKind = "failure";
    public const string MergeKind = "merge";
    public const string SplitKind = "split";
    public const string HeldChangeKind = "held-change";
    private const string FindingKind = "finding";

    public static CardDto For(
        WaitingItem item, IReadOnlyDictionary<TaskKey, SentCommand> sent, ItemOfferDto? offer, DateTimeOffset now)
    {
        var card = CardOf(item) with { Item = offer };
        if (TaskOf(item) is not { } task)
        {
            return card;
        }

        return card with { Commands = CommandOffer.Of(task, sent.GetValueOrDefault(task.Key), now) };
    }

    public static TaskRow? TaskOf(WaitingItem item) => item switch
    {
        WaitingItem.Question question => question.Task,
        WaitingItem.Failure failure => failure.Task,
        WaitingItem.Merge merge => merge.Task,
        WaitingItem.Split split => split.Task,
        WaitingItem.HeldChange held => held.Task,
        WaitingItem.Finding => null,
        _ => throw new ArgumentOutOfRangeException(nameof(item), item, "Unknown waiting item."),
    };

    public static RepositoryItemId? ItemOf(WaitingItem item) => item switch
    {
        WaitingItem.Merge { Task: { PullRequest: { } number } task } => ItemOfPullRequest(task.Repository, number),
        WaitingItem.Finding { Issue: { } issue } finding => new RepositoryItemId(finding.Repository, issue),
        _ => null,
    };

    private static RepositoryItemId ItemOfPullRequest(RepositoryId repository, PullRequestNumber number) =>
        new(repository, new IssueNumber(number.Value));

    private static CardDto CardOf(WaitingItem item) => item switch
    {
        WaitingItem.Question question => ForTask(
            QuestionKind, question.Since, question.Task,
            who: question.Asked is { } asked ? RoleWords.RoleOf(asked.AskedBy) : RoleWords.CadeAuthor)
            with { Text = question.Asked?.Text },
        WaitingItem.Failure failure => ForTask(
            FailureKind, failure.Since, failure.Task, who: RoleWords.CadeAuthor)
            with
            {
                FailedRungs = [.. failure.FailedRungs.Select(RunLines.TextOf)],
                ReviewReasons = failure.ReviewReasons,
            },
        WaitingItem.Merge merge => ForTask(MergeKind, merge.Since, merge.Task, who: RoleWords.ReviewerRole)
            with
            {
                Link = GitHubLinks.PullRequestOf(merge.Task.Repository, merge.Task.PullRequest),
                Reason = merge.Decision?.Category,
                ReviewReasons = merge.Decision?.ReviewReasons ?? [],
            },
        WaitingItem.Split split => ForTask(SplitKind, split.Since, split.Task, who: RoleWords.PlannerRole)
            with { Children = [.. split.Children.Select(SplitChildDto.For)] },
        WaitingItem.HeldChange held => ForTask(HeldChangeKind, held.Since, held.Task, who: RoleWords.CadeAuthor),
        WaitingItem.Finding finding => new CardDto(
            Kind: FindingKind,
            Since: finding.Since,
            Task: null,
            Repository: finding.Repository.Value,
            Link: GitHubLinks.IssueOf(finding.Repository, finding.Issue),
            Who: RoleWords.TriageRole,
            Reason: finding.TriageReason,
            Text: finding.Text,
            Path: finding.Path,
            FailedRungs: [],
            ReviewReasons: [],
            Children: [],
            PullRequest: null,
            Commands: null,
            Item: null),
        _ => throw new ArgumentOutOfRangeException(nameof(item), item, "Unknown waiting item."),
    };

    private static CardDto ForTask(string kind, DateTimeOffset since, TaskRow task, string who) => new(
        Kind: kind,
        Since: since,
        Task: TaskRefDto.For(task),
        Repository: task.Repository.Value,
        Link: GitHubLinks.IssueOf(task.Repository, task.Issue),
        Who: who,
        Reason: task.StateReason,
        Text: null,
        Path: null,
        FailedRungs: [],
        ReviewReasons: [],
        Children: [],
        PullRequest: task.PullRequest?.Value,
        Commands: null,
        Item: null);

    // The cases must stay the same as the rules by which the port lists what waits for the owner.
    public static string? WaitsForOf(TaskRow task) => task.State switch
    {
        TaskState.AwaitingAnswer => QuestionKind,
        TaskState.NeedsHuman => FailureKind,
        TaskState.Delivered when task.MergeState == PullRequestState.Open => MergeKind,
        TaskState.AwaitingDecision => task.HasOpenSplit ? SplitKind : HeldChangeKind,
        _ => null,
    };
}
