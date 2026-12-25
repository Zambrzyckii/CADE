using Cade.Domain.Repositories.PullRequests;

namespace Cade.Application.Outbox;

public sealed record UpdatePullRequestPayload(PullRequestDraft Draft, int Number);
