using Cade.Domain.Repositories.PullRequests;
using Cade.Domain.Tasks;

namespace Cade.Application.Panel.Statistics;

public sealed record OpenedPullRequest(
    TaskKey Task, PullRequestNumber Number, DateTimeOffset OpenedAt, DateTimeOffset TaskCreatedAt);
