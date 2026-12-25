using Cade.Domain.Repositories;
using Cade.Domain.Tasks;

namespace Cade.Application.Delivery;

/// <summary>
/// The window opens at StateSince.
/// ListensToOwner is true only for an issue task, because the owner's comments of no other task are read.
/// </summary>
public sealed record ReviewWindow(
    TaskKey TaskKey, TaskId Task, RepositoryId Repository, PullRequestNumber PullRequestNumber, DateTimeOffset StateSince,
    bool ListensToOwner);
