using Cade.Application.Outbox;
using Cade.Application.Ports;
using Cade.Domain.Repositories;
using Cade.Domain.Secrets;

namespace Cade.Application.Delivery;

public sealed class PullRequestPublisher(IRepositoryHost host)
{
    public Task<PullRequestRef> PublishAsync(PullRequestDraft draft, SecretSet secrets, CancellationToken ct) =>
        PublishAsync(draft, secrets, false, null, ct);

    // An update-only publish belongs to a continuation. The owner may have closed the pull request meanwhile, and a new one
    // would have no decision behind it.
    public async Task<PullRequestRef> PublishAsync(
        PullRequestDraft draft, SecretSet secrets, bool updateOnly, int? number, CancellationToken ct)
    {
        var existing = await host.FindOpenPullRequestAsync(draft, secrets, ct);
        if (existing is null)
        {
            if (updateOnly)
            {
                var named = number is { } known ? $"pull request #{known}" : "the pull request";
                throw new OutboxRefusedException($"{named} is no longer open, CADE did not open a new one");
            }

            return await host.CreatePullRequestAsync(draft, secrets, ct);
        }

        if (existing.Body != draft.Body)
        {
            await host.UpdatePullRequestBodyAsync(draft.Repository, existing.Ref.Number, draft.Body, secrets, ct);
        }

        return existing.Ref;
    }
}
