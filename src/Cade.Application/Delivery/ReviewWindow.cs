using Cade.Domain.Repositories;
using Cade.Domain.Tasks;

namespace Cade.Application.Delivery;

// The time after a delivery in which the listed external reviewers write on the pull request. It opens at StateSince.
// ListensToOwner is true for an issue task, because the issue poller reads the owner's comments of no other task.
public sealed record ReviewWindow(
    TaskKey TaskKey, TaskId Task, RepositoryId Repository, PullRequestNumber PullRequestNumber, DateTimeOffset StateSince,
    bool ListensToOwner);
