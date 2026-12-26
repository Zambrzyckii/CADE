using Cade.Domain.Repositories.PullRequests;

namespace Cade.Application.Outbox.PullRequests;

public sealed record OpenPullRequestPayload(PullRequestDraft Draft);
