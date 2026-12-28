using Cade.Domain.Repositories.Items;

namespace Cade.Application.Outbox.PullRequests;

public sealed record ClosePullRequestPayload(RepositoryItemId Item);
