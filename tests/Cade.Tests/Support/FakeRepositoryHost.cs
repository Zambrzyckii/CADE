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
    private readonly List<OpenPullRequest> _updated = [];
    private readonly Dictionary<(string Head, string Base), OpenPullRequest> _open = [];

    public OpenPullRequest? ExistingPullRequest { get; set; }

    public Exception? LookupFailure { get; set; }

    public IReadOnlyList<PullRequestDraft> Created => _created;

    public IReadOnlyList<string> CreateTokens => _createTokens;

    public IReadOnlyList<OpenPullRequest> Updated => _updated;

    public RemoteUrl CloneUrl(RepositoryId repository) => RemoteUrl.Parse(remotePath);

    public RemoteTarget PushTarget(RepositoryId repository, SecretSet secrets) => new(CloneUrl(repository), null);

    public string? BodyOf(AgentBranch head) =>
        _open.FirstOrDefault(entry => entry.Key.Head == head.Value).Value?.Body ?? ExistingPullRequest?.Body;

    public Task<OpenPullRequest?> FindOpenPullRequestAsync(PullRequestDraft draft, SecretSet secrets, CancellationToken ct)
    {
        if (LookupFailure is not null)
        {
            return Task.FromException<OpenPullRequest?>(LookupFailure);
        }

        return Task.FromResult(_open.GetValueOrDefault((draft.Head.Value, draft.Base.Value)) ?? ExistingPullRequest);
    }

    public Task<PullRequestRef> CreatePullRequestAsync(PullRequestDraft draft, SecretSet secrets, CancellationToken ct)
    {
        _created.Add(draft);
        _createTokens.Add(secrets.Get(GitHubSecretKeys.Token).Value);
        var reference = new PullRequestRef(_created.Count, new Uri($"https://example.invalid/pr/{_created.Count}"));
        _open[(draft.Head.Value, draft.Base.Value)] = new OpenPullRequest(reference, draft.Body);
        return Task.FromResult(reference);
    }

    public Task UpdatePullRequestBodyAsync(
        RepositoryId repository, int number, string body, SecretSet secrets, CancellationToken ct)
    {
        var key = _open.Where(entry => entry.Value.Ref.Number == number).Select(entry => entry.Key).FirstOrDefault();
        if (key != default)
        {
            _open[key] = _open[key] with { Body = body };
        }
        else if (ExistingPullRequest?.Ref.Number == number)
        {
            ExistingPullRequest = ExistingPullRequest with { Body = body };
        }

        _updated.Add(new OpenPullRequest(new PullRequestRef(number, new Uri($"https://example.invalid/pr/{number}")), body));
        return Task.CompletedTask;
    }
}
