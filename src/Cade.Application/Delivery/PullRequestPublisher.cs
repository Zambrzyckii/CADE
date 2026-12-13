using Cade.Application.Ports;
using Cade.Domain.Repositories;
using Cade.Domain.Secrets;

namespace Cade.Application.Delivery;

public sealed class PullRequestPublisher(IRepositoryHost host)
{
    public async Task<PullRequestRef> PublishAsync(PullRequestDraft draft, SecretSet secrets, CancellationToken ct)
    {
        var existing = await host.FindOpenPullRequestAsync(draft, secrets, ct);
        if (existing is null)
        {
            return await host.CreatePullRequestAsync(draft, secrets, ct);
        }

        if (existing.Body != draft.Body)
        {
            await host.UpdatePullRequestBodyAsync(draft.Repository, existing.Ref.Number, draft.Body, secrets, ct);
        }

        return existing.Ref;
    }
}
