using Cade.Domain.Repositories.PullRequests;

namespace Cade.Application.Delivery;

public sealed record PullRequestLink(PullRequestNumber Number, PullRequestState State);
