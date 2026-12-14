using Cade.Domain.Repositories;
using Cade.Domain.Tasks;

namespace Cade.Application.Queue;

public sealed record NewTask(
    TaskSource Source, string ExternalId, TaskSpec Spec, RepositoryId Repository, BranchName BaseBranch, int Priority)
{
    public int? IssueNumber { get; init; }

    public IReadOnlyList<string> Labels { get; init; } = [];
}
