using Cade.Domain.Repositories;
using Cade.Domain.Repositories.PullRequests;
using Cade.Domain.Tasks;

namespace Cade.Application.Delivery.ExternalReview;

// ListensToOwner is true only for an issue task.
public sealed record ReviewWindow(
    TaskKey TaskKey, TaskId Task, int Attempt, RepositoryId Repository, PullRequestNumber PullRequestNumber,
    DateTimeOffset StateSince, bool ListensToOwner);
