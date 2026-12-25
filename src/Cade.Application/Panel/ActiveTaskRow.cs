using Cade.Domain.Repositories;
using Cade.Domain.Tasks;

namespace Cade.Application.Panel;

public sealed record ActiveTaskRow(
    TaskKey Key, TaskId Id, RepositoryId Repository, string Title, IssueNumber? Issue, TaskKind Kind, TaskState State,
    int Attempt, DateTimeOffset StateSince, bool HasLiveLease);
