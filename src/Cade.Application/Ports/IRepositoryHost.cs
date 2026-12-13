using Cade.Application.Delivery;
using Cade.Domain.Repositories;
using Cade.Domain.Secrets;

namespace Cade.Application.Ports;

public interface IRepositoryHost
{
    RemoteUrl CloneUrl(RepositoryId repository);

    RemoteTarget PushTarget(RepositoryId repository, SecretSet secrets);

    // Looks the pull request up by the head and the base of the draft.
    Task<OpenPullRequest?> FindOpenPullRequestAsync(PullRequestDraft draft, SecretSet secrets, CancellationToken ct);

    Task<PullRequestRef> CreatePullRequestAsync(PullRequestDraft draft, SecretSet secrets, CancellationToken ct);

    Task UpdatePullRequestBodyAsync(RepositoryId repository, int number, string body, SecretSet secrets, CancellationToken ct);

    // Merged when GitHub says the pull request is merged, Closed when it is closed without a merge, else Open.
    Task<PullRequestState> GetPullRequestStateAsync(RepositoryId repository, int number, SecretSet secrets, CancellationToken ct);
}
