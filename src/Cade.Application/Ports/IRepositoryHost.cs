using Cade.Application.Delivery;
using Cade.Domain.Repositories;
using Cade.Domain.Secrets;

namespace Cade.Application.Ports;

public interface IRepositoryHost
{
    RemoteUrl CloneUrl(RepositoryId repository);

    RemoteTarget PushTarget(RepositoryId repository, SecretSet secrets);

    Task<Uri?> FindOpenPullRequestAsync(PullRequestDraft draft, SecretSet secrets, CancellationToken ct);

    Task<Uri> CreatePullRequestAsync(PullRequestDraft draft, SecretSet secrets, CancellationToken ct);
}
