using Cade.Domain.Repositories;
using Cade.Domain.Tasks;

namespace Cade.Application.Panel;

/// <summary>HasLiveLease is judged by the clock of the database.</summary>
public sealed record ActiveTaskRow(
    TaskKey Key, TaskId Id, RepositoryId Repository, string Title, IssueNumber? Issue, TaskKind Kind, TaskState State,
    int Attempt, DateTimeOffset StateSince, bool HasLiveLease);
