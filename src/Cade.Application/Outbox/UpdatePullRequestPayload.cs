using Cade.Domain.Repositories;

namespace Cade.Application.Outbox;

public sealed record UpdatePullRequestPayload(PullRequestDraft Draft, int Number);
