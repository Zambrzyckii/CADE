using Cade.Domain.Repositories;

namespace Cade.Application.Outbox;

public sealed record OpenPullRequestPayload(PullRequestDraft Draft, bool UpdateOnly = false, int? Number = null);
