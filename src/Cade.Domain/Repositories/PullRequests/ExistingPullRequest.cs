namespace Cade.Domain.Repositories.PullRequests;

public sealed record ExistingPullRequest(PullRequestRef Ref, string Body);
