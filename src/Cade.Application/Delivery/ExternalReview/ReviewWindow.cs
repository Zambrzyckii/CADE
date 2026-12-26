using Cade.Domain.Repositories;
using Cade.Domain.Repositories.PullRequests;
using Cade.Domain.Tasks;

namespace Cade.Application.Delivery.ExternalReview;

/// <summary>ListensToOwner is true only for an issue task.</summary>
public sealed record ReviewWindow(
    TaskKey TaskKey, TaskId Task, RepositoryId Repository, PullRequestNumber PullRequestNumber, DateTimeOffset StateSince,
    bool ListensToOwner);
