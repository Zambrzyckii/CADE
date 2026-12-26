using Cade.Application.Ports.Repositories;
using Cade.Domain.Errors;
using Cade.Domain.Repositories.PullRequests;
using Cade.Domain.Secrets;

namespace Cade.Application.Delivery.PullRequests;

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
    /// Throws <see cref="StateChangedException"/> when the pull request is no longer open.
    /// It never opens a new one.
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
