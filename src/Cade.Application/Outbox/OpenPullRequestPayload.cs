using Cade.Domain.Repositories;

namespace Cade.Application.Outbox;

public sealed record OpenPullRequestPayload(PullRequestDraft Draft);
