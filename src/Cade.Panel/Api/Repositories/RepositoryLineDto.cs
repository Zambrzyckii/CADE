using Cade.Application.Panel.Items;

namespace Cade.Panel.Api.Repositories;

internal sealed record RepositoryLineDto(
    string Repository, string Branch, int OpenIssues, int OpenPullRequests, int DecisionsWaiting, DateTimeOffset? ReadAt,
    DateTimeOffset? FailedAt, string? Failure)
{
    public static RepositoryLineDto For(CopiedRepository copy, int decisionsWaiting) => new(
        Repository: copy.Repository.Value,
        Branch: copy.BaseBranch,
        OpenIssues: copy.OpenIssues,
        OpenPullRequests: copy.OpenPullRequests,
        DecisionsWaiting: decisionsWaiting,
        ReadAt: copy.ReadAt,
        FailedAt: copy.FailedAt,
        Failure: copy.Failure);
}
