using Cade.Domain.Repositories;
using Cade.Domain.Repositories.Items;

namespace Cade.Application.Outbox.PullRequests;

public sealed record MergePullRequestPayload(RepositoryItemId Item, CommitId Head, string BaseBranch);
