using Cade.Application.Delivery;
using Cade.Domain.Secrets;

namespace Cade.Application.Outbox;

public sealed class OpenPullRequestHandler(PullRequestPublisher publisher) : IOutboxHandler
{
    public OutboxActionType Type => OutboxActionType.OpenPullRequest;

    public async Task<OutboxResult> ExecuteAsync(OutboxAction action, SecretSet secrets, CancellationToken ct)
    {
        var payload = (OpenPullRequestPayload)action.Payload;
        return new OutboxResult.PullRequestOpened(
            await publisher.PublishAsync(payload.Draft, secrets, payload.UpdateOnly, payload.Number, ct));
    }
}
