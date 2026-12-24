using Cade.Application.Panel;

namespace Cade.Panel.Api;

internal sealed record CardDto(
    string Kind, DateTimeOffset Since, TaskRefDto? Task, string Repository, string? Link, string Who, string? Reason,
    string? Text, string? Path, IReadOnlyList<string> FailedRungs, IReadOnlyList<string> ReviewReasons,
    IReadOnlyList<SplitChildDto> Children, int? PullRequest)
{
    public const string QuestionKind = "question";
    public const string FailureKind = "failure";
    public const string MergeKind = "merge";
    public const string SplitKind = "split";
    public const string HeldChangeKind = "held-change";
    private const string FindingKind = "finding";

    public static CardDto For(WaitingItem item) => item switch
    {
        WaitingItem.Question question => ForTask(
            QuestionKind, question.Since, question.Task,
            // Without a stored question the card quotes the state reason alone, which CADE wrote.
            who: question.Asked is { } asked ? RunLineDto.RoleOf(asked.AskedBy) : RunLineDto.CadeAuthor)
            with { Text = question.Asked?.Text },
        WaitingItem.Failure failure => ForTask(
            FailureKind, failure.Since, failure.Task, who: RunLineDto.CadeAuthor)
            with
            {
                FailedRungs = [.. failure.FailedRungs.Select(RunLineDto.TextOf)],
                ReviewReasons = failure.ReviewReasons,
            },
        WaitingItem.Merge merge => ForTask(MergeKind, merge.Since, merge.Task, who: RunLineDto.ReviewerRole)
            with
            {
                Link = GitHubLinks.PullRequestOf(merge.Task.Repository, merge.Task.PullRequest),
                Reason = merge.Decision?.Category,
                ReviewReasons = merge.Decision?.ReviewReasons ?? [],
            },
        WaitingItem.Split split => ForTask(SplitKind, split.Since, split.Task, who: RunLineDto.PlannerRole)
            with { Children = [.. split.Children.Select(SplitChildDto.For)] },
        WaitingItem.HeldChange held => ForTask(HeldChangeKind, held.Since, held.Task, who: RunLineDto.CadeAuthor),
        WaitingItem.Finding finding => new CardDto(
            Kind: FindingKind,
            Since: finding.Since,
            Task: null,
            Repository: finding.Repository.Value,
            Link: GitHubLinks.IssueOf(finding.Repository, finding.Issue),
            Who: RunLineDto.TriageRole,
            Reason: finding.TriageReason,
            Text: finding.Text,
            Path: finding.Path,
            FailedRungs: [],
            ReviewReasons: [],
            Children: [],
            PullRequest: null),
        _ => throw new ArgumentOutOfRangeException(nameof(item), item, "Unknown waiting item."),
    };

    // What every card of a task holds. Each case adds what only it has.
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
        PullRequest: task.PullRequest?.Value);
}
