using Cade.Application.Intake.Commands;
using Cade.Application.Intake.OwnerComments;
using Cade.Application.Outbox;
using Cade.Application.Outbox.Commands;
using Cade.Application.Outbox.Comments;
using Cade.Application.Outbox.Issues;
using Cade.Application.Outbox.Labels;
using Cade.Application.Ports;
using Cade.Application.Ports.Repositories;
using Cade.Application.Ports.Tasks;
using Cade.Application.Tasks;
using Cade.Domain.Issues;
using Cade.Domain.Repositories;
using Cade.Domain.Secrets;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace Cade.Application.Delivery.ExternalReview;

public sealed class ReviewRounds(
    IDeliveryLedger ledger, IRepositoryHost host, IHarness harness, ISecretStore secrets, IOptions<DeliveryOptions> options,
    TimeProvider clock, ILogger<MergeObserver> logger)
{
    public const string Started = "CADE read the review on this pull request and started one fix round.";

    internal static readonly OutboxPurpose RoundPurpose = OutboxPurpose.For("review-round");

    public async Task ObserveAsync(CancellationToken ct)
    {
        var length = TimeSpan.FromMinutes(options.Value.ExternalReviewWindowMinutes);
        var windows = await ledger.ClosedReviewWindowsAsync(clock.GetUtcNow() - length, ct);
        if (windows.Count == 0)
        {
            return;
        }

        var loaded = secrets.Read();
        foreach (var window in windows)
        {
            try
            {
                await ReadAsync(window, window.StateSince + length, loaded, ct);
            }
            catch (OperationCanceledException) when (ct.IsCancellationRequested)
            {
                throw;
            }
            catch (Exception exception)
            {
                Log.ReviewRoundFailed(
                    logger, window.PullRequestNumber.Value, window.Task.Value, loaded.Redact(exception.Message));
            }
        }
    }

    private async Task ReadAsync(ReviewWindow window, DateTimeOffset end, SecretSet loaded, CancellationToken ct)
    {
        var reviewers = harness.ReadPolicy(window.Repository).ExternalReviewers;
        if (reviewers.Count == 0)
        {
            return;
        }

        var comments = await host.ListCommentsAsync(
            window.Repository, IssueNumber.Of(window.PullRequestNumber), ListeningStart.Of(window.StateSince), loaded, ct);
        if (await HasWaitingFixAsync(window, comments, loaded, ct))
        {
            Log.ReviewWindowLeft(logger, window.PullRequestNumber.Value, window.Task.Value);
            return;
        }

        var texts = await TextsAsync(window, end, reviewers, comments, loaded, ct);
        var round = new ReviewRound(
            TaskKey: window.TaskKey,
            PullRequestNumber: window.PullRequestNumber,
            WindowClosedAt: end,
            Texts: texts,
            Request: FixBriefs.ForExternalReview(texts));
        var result = await ledger.RecordReviewRoundAsync(
            round, SpecAppendix.ForExternalReview(texts), round.Started ? StartedActionsFor(window) : [], ct);
        if (result == ReviewRoundResult.FixWaits)
        {
            Log.ReviewWindowLeft(logger, window.PullRequestNumber.Value, window.Task.Value);
            return;
        }

        Log.ReviewWindowRead(logger, window.PullRequestNumber.Value, window.Task.Value, texts.Count, result);
    }

    /// <summary>
    /// A round that starts makes a waiting /fix older than the task state, so the poller would never apply it.
    /// So the window waits for the poller, also for a /fix written after its end.
    /// </summary>
    private async Task<bool> HasWaitingFixAsync(
        ReviewWindow window, IReadOnlyList<IssueCommentSnapshot> comments, SecretSet loaded, CancellationToken ct)
    {
        if (!window.ListensToOwner)
        {
            return false;
        }

        var fixes = comments
            .Where(comment => IsWaitingFix(comment, window))
            .ToList();
        if (fixes.Count == 0)
        {
            return false;
        }

        var owner = await host.IdentityAsync(loaded, ct);
        return fixes.Any(comment => comment.Author.Id == owner.Id);
    }

    private async Task<IReadOnlyList<ReviewText>> TextsAsync(
        ReviewWindow window, DateTimeOffset end, IReadOnlyList<long> reviewers, IReadOnlyList<IssueCommentSnapshot> comments,
        SecretSet loaded, CancellationToken ct)
    {
        var (repository, number) = (window.Repository, window.PullRequestNumber);
        var since = ListeningStart.Of(window.StateSince);
        var reviews = await host.ListReviewsAsync(repository, number, loaded, ct);
        var reviewComments = await host.ListReviewCommentsAsync(repository, number, since, loaded, ct);

        ReviewText[] written =
        [
            .. comments
                .Where(comment => HasText(comment.Body) && !IsOwn(comment))
                .Select(comment => new ReviewText(
                    ReviewText.CommentSource, comment.Id, comment.Author, comment.CreatedAt, comment.Body)),
            .. reviews
                .Where(review => HasText(review.Body) && review.State != ReviewState.Pending)
                .Select(review => new ReviewText(
                    ReviewText.ReviewSource, review.Id, review.Author, review.SubmittedAt, review.Body)),
            .. reviewComments
                .Where(comment => HasText(comment.Body))
                .Select(comment => new ReviewText(
                    ReviewText.ReviewCommentSource, comment.Id, comment.Author, comment.CreatedAt,
                    $"File: {comment.Path}\n\n{comment.Body}")),
        ];
        return
        [
            .. written
                .Where(text => reviewers.Contains(text.Author.Id) && text.At >= since && text.At <= end)
                .OrderBy(text => text.At)
                .ThenBy(text => text.Id),
        ];
    }

    private static bool HasText(string body) => !string.IsNullOrWhiteSpace(body);

    private static bool IsWaitingFix(IssueCommentSnapshot comment, ReviewWindow window)
    {
        if (comment.CreatedAt < ListeningStart.Of(window.StateSince))
        {
            return false;
        }

        var text = CommandMarker.OwnerText(comment.Body, window.TaskKey, window.Attempt);

        return text is not null && OwnerComment.Parse(text) is FixComment;
    }

    private static bool IsOwn(IssueCommentSnapshot comment) =>
        comment.Body.Contains(OutboxMarker.Prefix, StringComparison.Ordinal);

    private static IReadOnlyList<NewOutboxAction> StartedActionsFor(ReviewWindow window)
    {
        var target = IssueTarget.Issue(window.PullRequestNumber.Value);
        return
        [
            new NewOutboxAction(
                OutboxActionType.RemoveLabels,
                new RemoveLabelsPayload(window.Repository, target, [WritableLabel.AwaitingOwner]),
                RoundPurpose),
            new NewOutboxAction(
                OutboxActionType.PostComment, new PostCommentPayload(window.Repository, target, Started), RoundPurpose),
        ];
    }
}
