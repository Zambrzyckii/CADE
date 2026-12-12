using Cade.Adapters.GitHub;
using Cade.Application.Delivery;
using Cade.Application.Ports;
using Cade.Domain.Repositories;
using Cade.Domain.Secrets;

namespace Cade.Tests.Support;

public sealed class FakeRepositoryHost(string remotePath) : IRepositoryHost
{
    private readonly List<PullRequestDraft> _created = [];
    private readonly List<string> _createTokens = [];

    public Uri? ExistingPullRequest { get; set; }

    public IReadOnlyList<PullRequestDraft> Created => _created;

    public IReadOnlyList<string> CreateTokens => _createTokens;

    public RemoteUrl CloneUrl(RepositoryId repository) => RemoteUrl.Parse(remotePath);

    public RemoteTarget PushTarget(RepositoryId repository, SecretSet secrets) => new(CloneUrl(repository), null);

    public Task<Uri?> FindOpenPullRequestAsync(PullRequestDraft draft, SecretSet secrets, CancellationToken ct) =>
        Task.FromResult(ExistingPullRequest);

    public Task<Uri> CreatePullRequestAsync(PullRequestDraft draft, SecretSet secrets, CancellationToken ct)
    {
        _created.Add(draft);
        _createTokens.Add(secrets.Get(GitHubSecretKeys.Token).Value);
        return Task.FromResult(new Uri("https://example.invalid/pr/1"));
    }
}
