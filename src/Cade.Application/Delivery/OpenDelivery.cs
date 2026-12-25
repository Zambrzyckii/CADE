using Cade.Domain.Repositories;
using Cade.Domain.Repositories.PullRequests;
using Cade.Domain.Tasks;
using Cade.Domain.Tasks.Lifecycle;

namespace Cade.Application.Delivery;

public sealed record OpenDelivery(
    TaskKey TaskKey, TaskId Task, RepositoryId Repository, PullRequestNumber PullRequestNumber, CommitId PushedCommit,
    TaskState State, int Attempt, DateTimeOffset StateSince);
