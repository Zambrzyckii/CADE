using Octokit;

namespace Apss.Worker.Delivery;

public sealed class GitHubPullRequestOpener(string token) : IPullRequestOpener
{
    private readonly GitHubClient _client = new(new ProductHeaderValue("apss")) { Credentials = new Credentials(token) };

    public async Task<Uri> OpenOrReuseAsync(PullRequestDraft draft, CancellationToken ct)
    {
        var request = new PullRequestRequest
        {
            State = ItemStateFilter.Open,
            Head = $"{draft.Owner}:{draft.Head}",
            Base = draft.Base
        };
        var existing = await _client.PullRequest.GetAllForRepository(draft.Owner, draft.Repo, request).WaitAsync(ct);
        if (existing.Count > 0)
        {
            return new Uri(existing[0].HtmlUrl);
        }

        var created = await _client.PullRequest
            .Create(draft.Owner, draft.Repo, new NewPullRequest(draft.Title, draft.Head, draft.Base) { Body = draft.Body })
            .WaitAsync(ct);
        return new Uri(created.HtmlUrl);
    }
}
