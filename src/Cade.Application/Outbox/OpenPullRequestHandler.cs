using Cade.Application.Delivery;
using Cade.Domain.Secrets;

namespace Cade.Application.Outbox;

public sealed class OpenPullRequestHandler(PullRequestPublisher publisher) : IOutboxHandler
{
    public OutboxActionType Type => OutboxActionType.OpenPullRequest;

    public async Task<OutboxResult> ExecuteAsync(OutboxAction action, SecretSet secrets, CancellationToken ct)
    {
        var pullRequest = action.Payload switch
        {
            OpenPullRequestPayload open => await publisher.OpenAsync(open.Draft, secrets, ct),
            UpdatePullRequestPayload update => await publisher.UpdateAsync(update.Draft, update.Number, secrets, ct),
            _ => throw new InvalidOperationException($"Unknown pull request payload {action.Payload.GetType().Name}."),
        };
        return new OutboxResult.PullRequestOpened(pullRequest);
    }
}
