using Cade.Domain.Repositories.PullRequests;

namespace Cade.Application.Outbox;

public sealed record OpenPullRequestPayload(PullRequestDraft Draft);
