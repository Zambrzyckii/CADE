using Cade.Domain.Issues;
using Cade.Domain.Repositories;

namespace Cade.Application.Panel.Items;

public sealed record CopiedRepository(
    RepositoryId Repository, string BaseBranch, HostUser Owner, DateTimeOffset? ReadAt, DateTimeOffset? FailedAt,
    string? Failure, int OpenIssues, int OpenPullRequests);
