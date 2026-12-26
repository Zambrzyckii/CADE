using Cade.Domain.Repositories.PullRequests;

namespace Cade.Application.Outbox.PullRequests;

public sealed record UpdatePullRequestPayload(PullRequestDraft Draft, int Number);
