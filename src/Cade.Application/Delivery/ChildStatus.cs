using Cade.Domain.Repositories;
using Cade.Domain.Tasks;

namespace Cade.Application.Delivery;

public sealed record ChildStatus(TaskId Id, IssueNumber Issue, TaskState State, PullRequestState? MergeState);
