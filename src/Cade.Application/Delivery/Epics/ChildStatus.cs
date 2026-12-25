using Cade.Domain.Repositories;
using Cade.Domain.Repositories.PullRequests;
using Cade.Domain.Tasks;
using Cade.Domain.Tasks.Lifecycle;

namespace Cade.Application.Delivery.Epics;

public sealed record ChildStatus(TaskId Id, IssueNumber Issue, TaskState State, PullRequestState? MergeState);
