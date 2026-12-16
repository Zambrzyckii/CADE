namespace Cade.Domain.Repositories;

public sealed record ExistingPullRequest(PullRequestRef Ref, string Body);
