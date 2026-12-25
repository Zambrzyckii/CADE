using Cade.Application.Ports;
using Cade.Domain.Errors;
using Cade.Domain.Repositories;
using Cade.Domain.Secrets;

namespace Cade.Application.Delivery;

public sealed class PullRequestPublisher(IRepositoryHost host)
{
    public async Task<PullRequestRef> OpenAsync(PullRequestDraft draft, SecretSet secrets, CancellationToken ct)
    {
        var existing = await host.FindOpenPullRequestAsync(draft.Repository, draft.Head, draft.Base, secrets, ct);
        if (existing is null)
        {
            return await host.CreatePullRequestAsync(draft, secrets, ct);
        }

        return await RefreshBodyAsync(draft, existing, secrets, ct);
    }

    /// <summary>
    /// Throws <see cref="StateChangedException"/> when the owner closed the pull request meanwhile.
    /// It never opens a new one, because a new pull request would have no decision behind it.
    /// </summary>
    public async Task<PullRequestRef> UpdateAsync(PullRequestDraft draft, int number, SecretSet secrets, CancellationToken ct)
    {
        var existing = await host.FindOpenPullRequestAsync(draft.Repository, draft.Head, draft.Base, secrets, ct)
            ?? throw new StateChangedException($"pull request #{number} is no longer open, CADE did not open a new one");
        return await RefreshBodyAsync(draft, existing, secrets, ct);
    }

    private async Task<PullRequestRef> RefreshBodyAsync(
        PullRequestDraft draft, ExistingPullRequest existing, SecretSet secrets, CancellationToken ct)
    {
        if (existing.Body != draft.Body)
        {
            await host.UpdatePullRequestBodyAsync(
                draft.Repository, new PullRequestNumber(existing.Ref.Number), draft.Body, secrets, ct);
        }

        return existing.Ref;
    }
}
