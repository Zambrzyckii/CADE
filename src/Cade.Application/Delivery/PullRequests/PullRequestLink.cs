using Cade.Domain.Repositories.PullRequests;

namespace Cade.Application.Delivery.PullRequests;

public sealed record PullRequestLink(PullRequestNumber Number, PullRequestState State);
