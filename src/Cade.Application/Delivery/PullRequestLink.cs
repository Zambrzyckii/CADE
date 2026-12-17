using Cade.Domain.Repositories;

namespace Cade.Application.Delivery;

public sealed record PullRequestLink(PullRequestNumber Number, PullRequestState State);
