using System.Globalization;
using Cade.Application.Delivery;
using Cade.Application.Ports;
using Cade.Domain.Repositories;
using Cade.Domain.Secrets;
using Microsoft.Extensions.Options;
using Octokit;

namespace Cade.Adapters.GitHub;

internal sealed class GitHubRepositoryHost(IOptions<GitHubOptions> options) : IRepositoryHost
{
    public RemoteUrl CloneUrl(RepositoryId repository) =>
        RemoteUrl.Parse(string.Format(CultureInfo.InvariantCulture, options.Value.CloneUrlTemplate, repository.ToString()));

    public RemoteTarget PushTarget(RepositoryId repository, SecretSet secrets) =>
        new(CloneUrl(repository), new RemoteCredentials(repository.Owner, secrets.Get(GitHubSecretKeys.Token)));

    public async Task<OpenPullRequest?> FindOpenPullRequestAsync(PullRequestDraft draft, SecretSet secrets, CancellationToken ct)
    {
        var request = new PullRequestRequest
        {
            State = ItemStateFilter.Open,
            Head = $"{draft.Repository.Owner}:{draft.Head}",
            Base = draft.Base.Value
        };
        var existing = await ClientFor(secrets).PullRequest
            .GetAllForRepository(draft.Repository.Owner, draft.Repository.Name, request)
            .WaitAsync(ct);
        return existing.Count > 0
            ? new OpenPullRequest(new PullRequestRef(existing[0].Number, new Uri(existing[0].HtmlUrl)), existing[0].Body ?? "")
            : null;
    }

    public async Task<PullRequestRef> CreatePullRequestAsync(PullRequestDraft draft, SecretSet secrets, CancellationToken ct)
    {
        var created = await ClientFor(secrets).PullRequest
            .Create(
                draft.Repository.Owner,
                draft.Repository.Name,
                new NewPullRequest(draft.Title.Value, draft.Head.Value, draft.Base.Value) { Body = draft.Body })
            .WaitAsync(ct);
        return new PullRequestRef(created.Number, new Uri(created.HtmlUrl));
    }

    public async Task UpdatePullRequestBodyAsync(
        RepositoryId repository, int number, string body, SecretSet secrets, CancellationToken ct)
    {
        await ClientFor(secrets).PullRequest
            .Update(repository.Owner, repository.Name, number, new PullRequestUpdate { Body = body })
            .WaitAsync(ct);
    }

    public async Task<PullRequestState> GetPullRequestStateAsync(
        RepositoryId repository, int number, SecretSet secrets, CancellationToken ct)
    {
        var pullRequest = await ClientFor(secrets).PullRequest.Get(repository.Owner, repository.Name, number).WaitAsync(ct);
        var head = CommitId.Parse(pullRequest.Head.Sha);
        if (pullRequest.Merged)
        {
            return new PullRequestState(PullRequestStatus.Merged, head, pullRequest.MergedAt);
        }

        return pullRequest.State.Value == ItemState.Closed
            ? new PullRequestState(PullRequestStatus.Closed, head, pullRequest.ClosedAt)
            : new PullRequestState(PullRequestStatus.Open, head, null);
    }

    private GitHubClient ClientFor(SecretSet secrets) =>
        new(new ProductHeaderValue("cade"), new Uri(options.Value.ApiBaseUrl))
        {
            Credentials = new Credentials(secrets.Get(GitHubSecretKeys.Token).Value)
        };
}
